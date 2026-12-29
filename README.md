# 浮点 · 桌面版 2.1.2

[下载 Windows x64 便携包](https://github.com/w2697134/FloatingPoint/releases/download/desktop-v2.1.2/FloatingPoint-Desktop-2.1.2-win-x64.zip) · [校验值](https://github.com/w2697134/FloatingPoint/releases/download/desktop-v2.1.2/SHA256SUMS.txt)

基于实际使用的 Windows 桌面版源码构建。保留悬浮点、普通聊天、模型管理、截图、录音与回放、模拟打字、快捷键、公式与代码显示、代码样例验证。此版本不含内置 Agent、语音转写、模型权重、账号、密钥和个人记录。配置参考按钮仅复制供外部助手使用的说明。

## 给另一台电脑的 Agent

右键浮点 → 其他 → 模型管理。无需先添加供应商，顶部直接点「复制本地参考」或「复制云端参考」，粘贴给接收电脑的 Agent。编辑供应商时也有这两个按钮。它们复制的是内置参考值，并不读取当前用户填写的密钥和私有地址。

- [本地配置](src/reference/LOCAL.md) · 登录自启、Ollama、LM Studio、其他本地服务、冷启动和卸载验收。
- [云端配置](src/reference/CLOUD.md) · DeepSeek 示例、其他协议、鉴权位置及测试方法。

两份资料也放在 ZIP 的 reference 文件夹，未启动浮点时即可阅读。

## 本机 Ollama

启动浮点或打开聊天不预加载模型。首次发消息或手动测试连接时，若默认本机端口 11434 没有服务，会尝试后台启动本机已安装且签名有效的 Ollama。已运行的服务直接复用。自定义端口和远程服务请自行启动。浮点不自动安装 Ollama 或下载模型。

内置 Qwen 优先使用匹配上下文的标签，也能使用标准 qwen3.5:9b。本机 Ollama 对话请求指定 keep_alive 为 10m。空闲后释放模型，服务仍保持运行。其他应用再次调用同一模型时可能改变驻留时间。不会修改系统环境变量。

## 安装和连接

1. 用 SHA256SUMS.txt 核对 ZIP，完整解压到独立目录，保留 native 文件夹。退出其他浮点实例，运行浮点.exe。需要 Windows x64、.NET Framework 4.8 和 WebView2 Runtime。此包未签名，沿用桌面版管理员启动方式。不要关闭安全软件。
2. 双击浮点聊天，右键 → 其他 → 模型管理，添加供应商。填写用户指定的 URL、协议和模型，密钥由用户自己在本机填写。局域网以外的服务请使用 HTTPS。模型权重需自行获取。没有本机 Qwen 标签时，请添加 Ollama 供应商，使用 http://127.0.0.1:11434/api 获取本机实际安装的模型。LM Studio 的默认地址为 http://127.0.0.1:1234/v1，需先启动服务。
3. 云端用服务商对应的接口地址，OpenAI 兼容服务通常填到 /v1。Sub2API 请按分组选择 Responses、Chat Completions、Anthropic 或 Gemini。Flash 预设读取用户自己的 DEEPSEEK_API_KEY。点击测试识图和测试并保存，云端请求可能计费。切换到新保存的模型，用新会话发送无隐私的数字测试图，核验回复。
4. Ctrl+Alt+Y 开关聊天，Ctrl+Alt+J/K 手动或居中截图，Ctrl+Alt+V 录音控制条，Ctrl+Alt+P 模拟打字。可在其他 → 快捷键中修改。工具 → 录音可回放、另存或删除 WAV。
5. 数据保存在 %LOCALAPPDATA%\WinHelper。旧自用版可能共用该目录，请先备份。此包不会迁移 2.0.0 的 FloatingPoint.Public 数据。

## 使用注意

代码验证可能自动编译并运行模型生成的程序。仅连接可信服务并使用可信输入。Java、Python、C 和 C++ 验证依赖本机 JDK、Python、GCC 和 G++。资源限制不能替代安全隔离。启用本地模型思考时会记录加密运行日志。

## 构建

在 Windows 上用 PowerShell 运行 ./Package.ps1。程序使用预构建前端和随包依赖。需要更新前端时在 src/web 执行 npm ci 和 node build.cjs。第三方声明见 src/lib、src/web/dist 和 src/native。
