# 浮点 · Windows 桌面助手

[下载 2.2.0 便携 ZIP](https://github.com/w2697134/FloatingPoint/releases/download/desktop-v2.2.0/FloatingPoint-Desktop-2.2.0-win-x64.zip) · [校验值](https://github.com/w2697134/FloatingPoint/releases/download/desktop-v2.2.0/SHA256SUMS.txt) · [交给外部 Agent 的安装说明](AGENTS.md)

保留桌面浮点的普通 AI 聊天、图片问答、Markdown 和公式、样例验证、截图、系统录音、模拟打字和自定义快捷键。没有内置 Agent、转写引擎、模型权重或账号。

## 第一次使用

1. 在 Windows x64 上完整解压 ZIP，保留 native 目录，退出旧版再打开浮点.exe。需 .NET Framework 4.8 和 WebView2。程序未签名，启动会请求管理员权限。只在可信环境中使用。程序可能在本机编译、运行模型生成的代码。
2. 双击浮点，点输入框的「选择模型」。可以先用截图和录音，聊天前再配模型。
3. 选实际使用的服务，核对地址，点「获取模型」。也可以手填 ID，搜索、多选，再选首选模型。点「测试并保存」。需要看图时再点「测试识图」。云端测试可能计费。
4. 后续到右键浮点 → 其他 → 模型管理。可添加、编辑、删除供应商，设置默认模型。聊天框只显示已保存的模型。临时切换不改变下次启动默认值。

| 使用场景 | 选择 | 地址与驻留 |
| --- | --- | --- |
| 本机 Ollama | Ollama | http://127.0.0.1:11434/api · 自启服务、按需加载，空闲 10 分钟卸载模型 |
| 本机 LM Studio | LM Studio | http://127.0.0.1:1234/v1 · 开启服务器和 JIT，浮点请求 600 秒 TTL |
| 其他本地服务 | 对应原生或兼容协议 | 由服务端配置启动、加载和卸载 |
| 云端或网关 | 对应服务、Chat Completions、Responses、Anthropic 或 Gemini | 使用服务商提供的 HTTPS 基址和本人密钥，客户端不控制显存 |

[本地详细参考](src/reference/LOCAL.md) · [云端详细参考](src/reference/CLOUD.md)

首次没有预选供应商或指定模型。配置参考中的参数只作示例。模型管理和编辑页均可点「复制本地参考」或「复制云端参考」，将不含个人信息的内置说明发给外部助手。

## 快捷键

右键 → 其他 → 快捷键可修改、禁用或恢复默认值。

| 默认按键 | 功能 |
| --- | --- |
| Ctrl + Alt + Y | 聊天 |
| Ctrl + Alt + J / K | 手动截图 / 居中框选 |
| Ctrl + Alt + V | 录音控制条 |
| Ctrl + Alt + P | 模拟打字 |

## 数据与兼容

桌面版设置、历史和录音位于 %LOCALAPPDATA%\WinHelper。已有的桌面版自定义连接继续可用。此前固定的 Qwen 和 Flash 入口已移除，按实际环境添加一次即可。旧预设会话可查看，重新选模型后再提问。2.0.0 安装版的数据目录独立，不会自动导入。请备份后升级。Windows 窗口捕获保护不能保证拦截所有录屏方式。

密钥由当前 Windows 用户加密保存。开启本机 Ollama 思考时，本地加密日志可记录返回的思考片段。代码验证会使用本机 Java、Python、C、C++ 工具链，资源限制不能替代安全隔离，不要用不可信内容触发执行。

## 构建

在 Windows x64 用 PowerShell 7 运行 ./Package.ps1。前端已预构建，修改时在 src/web 执行 npm ci 及 node build.cjs。第三方声明见 src/lib、src/web/dist、src/native。
