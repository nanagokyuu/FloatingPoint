using System;
using System.IO;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;

// Elevated autostart via Windows Task Scheduler (Schedule.Service COM).
// Enforces directory ACL and Shell user SID checks to prevent local privilege escalation (CWE-732).
internal static class StartupTask {
    const string FolderName=@"\FloatingPoint";
    static string TaskName {
        get {
            using(var id=WindowsIdentity.GetCurrent()){
                string sid=id.User==null?"User":id.User.Value.Replace('-','_');
                return "AutoStart_"+sid;
            }
        }
    }
    internal static bool IsDirectoryProtected(string dir){
        try{
            var info=new DirectoryInfo(dir);
            if(!info.Exists)return false;
            var acl=info.GetAccessControl(AccessControlSections.Access);
            var rules=acl.GetAccessRules(true,true,typeof(SecurityIdentifier));
            var riskySids=new[]{
                new SecurityIdentifier("S-1-1-0"),      // Everyone
                new SecurityIdentifier("S-1-5-11"),     // Authenticated Users
                new SecurityIdentifier("S-1-5-32-545")  // BUILTIN\Users
            };
            FileSystemRights writeMask=FileSystemRights.WriteData|FileSystemRights.AppendData|
                FileSystemRights.CreateFiles|FileSystemRights.CreateDirectories|
                FileSystemRights.WriteAttributes|FileSystemRights.WriteExtendedAttributes|
                FileSystemRights.ChangePermissions|FileSystemRights.TakeOwnership;
            using(var current=WindowsIdentity.GetCurrent()){
                string progFiles=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                bool underProgramFiles=!String.IsNullOrEmpty(progFiles)&&
                    Path.GetFullPath(dir).StartsWith(Path.GetFullPath(progFiles)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
                foreach(FileSystemAccessRule rule in rules){
                    if(rule.AccessControlType!=AccessControlType.Allow)continue;
                    if((rule.FileSystemRights&writeMask)==0)continue;
                    var sid=rule.IdentityReference as SecurityIdentifier;
                    if(sid==null)continue;
                    foreach(var risky in riskySids)if(sid.Equals(risky))return false;
                    if(!underProgramFiles&&current.User!=null&&sid.Equals(current.User))return false;
                }
            }
            return true;
        }catch{return false;}
    }
    public static bool CanEnable(out string reason){
        if(!AppPaths.IsSameShellUser()){
            reason="当前以其他管理员账户提权运行，无法为桌面登录账户配置免 UAC 自启。";
            return false;
        }
        string dir=AppDomain.CurrentDomain.BaseDirectory;
        if(!IsDirectoryProtected(dir)){
            reason="便携目录普通进程可写，存在提权劫持风险。请使用安装包安装到 Program Files 后再开启。";
            return false;
        }
        reason=null;
        return true;
    }
    static dynamic Connect(){
        var type=Type.GetTypeFromProgID("Schedule.Service");
        if(type==null)throw new InvalidOperationException("任务计划服务不可用");
        dynamic svc=Activator.CreateInstance(type);
        svc.Connect();
        return svc;
    }
    public static bool IsEnabled(){
        try{
            dynamic svc=Connect();
            dynamic folder=svc.GetFolder(FolderName);
            dynamic task=folder.GetTask(TaskName);
            return task!=null&&(bool)task.Enabled;
        }catch{return false;}
    }
    public static bool SetEnabled(bool enable,out string error){
        error=null;
        if(enable&&!CanEnable(out error))return false;
        try{
            dynamic svc=Connect();
            dynamic root=svc.GetFolder(@"\");
            dynamic folder=null;
            try{folder=svc.GetFolder(FolderName);}catch{}
            if(!enable){
                if(folder!=null)try{folder.DeleteTask(TaskName,0);}catch{}
                return true;
            }
            if(folder==null)folder=root.CreateFolder("FloatingPoint");
            string exe=Assembly.GetExecutingAssembly().Location;
            string dir=Path.GetDirectoryName(exe);
            string userId;
            using(var id=WindowsIdentity.GetCurrent())userId=id.Name;
            dynamic def=svc.NewTask(0);
            def.RegistrationInfo.Description="浮点桌面助手（管理员登录自启）";
            def.Principal.UserId=userId;
            def.Principal.LogonType=3; // TASK_LOGON_INTERACTIVE_TOKEN
            def.Principal.RunLevel=1;  // TASK_RUNLEVEL_HIGHEST
            def.Settings.Enabled=true;
            def.Settings.DisallowStartIfOnBatteries=false;
            def.Settings.StopIfGoingOnBatteries=false;
            def.Settings.ExecutionTimeLimit="PT0S";
            def.Settings.MultipleInstances=2; // TASK_INSTANCES_IGNORE_NEW
            dynamic trigger=def.Triggers.Create(9); // TASK_TRIGGER_LOGON
            trigger.UserId=userId;
            trigger.Enabled=true;
            dynamic action=def.Actions.Create(0); // TASK_ACTION_EXEC
            action.Path=exe;
            action.WorkingDirectory=dir;
            folder.RegisterTaskDefinition(TaskName,def,6,null,null,3,null); // TASK_CREATE_OR_UPDATE
            return true;
        }catch(Exception ex){
            RunLog.Error("开机自启配置失败",ex);
            error="任务计划写入失败："+ex.Message;
            return false;
        }
    }
}
