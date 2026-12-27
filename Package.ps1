$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try{
    & ./src/Build.ps1 -TestBuild
    & ./tests/ProductTests.exe
    if($LASTEXITCODE){throw 'Test failed'}
    & ./src/Build.ps1
    New-Item -ItemType Directory -Path dist -Force|Out-Null
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip='dist/FloatingPoint-win-x64.zip'
    $pending=Join-Path $PSScriptRoot ('dist/'+[guid]::NewGuid().ToString('N')+'.zip')
    $archive=[IO.Compression.ZipFile]::Open($pending,[IO.Compression.ZipArchiveMode]::Create)
    try{
        $entries=@{'src/浮点.exe'='浮点.exe';'src/FloatingPoint.ico'='FloatingPoint.ico';'README.md'='README.md';'AGENT-SETUP.md'='AGENT-SETUP.md';'src/lib/Notices.txt'='Library-Notices.txt';'src/web/dist/notices.txt'='Web-Notices.txt'}
        foreach($file in Get-ChildItem src/native -Recurse -File){
            $entries[$file.FullName]=$file.FullName.Substring((Resolve-Path src).Path.Length+1).Replace('\','/')
        }
        foreach($path in $entries.Keys){
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,(Resolve-Path -LiteralPath $path).Path,$entries[$path])|Out-Null
        }
    }finally{$archive.Dispose()}
    Move-Item -LiteralPath $pending -Destination $zip -Force
    $exe='dist/FloatingPoint-Setup.exe'
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /codepage:65001 /t:winexe /platform:x64 /win32icon:src/FloatingPoint.ico /win32manifest:src/app.manifest /r:System.Windows.Forms.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:Microsoft.CSharp.dll "/resource:$zip,app.zip" "/out:$exe" Installer.cs
    if($LASTEXITCODE){throw 'Installer build failed'}
    $proc=Start-Process -FilePath (Resolve-Path $exe).Path -ArgumentList '--verify' -Wait -PassThru -WindowStyle Hidden
    if($proc.ExitCode){throw 'Installer verification failed'}
    Get-FileHash $exe,$zip|ForEach-Object {"$($_.Hash)  $(Split-Path $_.Path -Leaf)"}|Set-Content dist/SHA256SUMS.txt -Encoding ascii
}finally{Pop-Location}

