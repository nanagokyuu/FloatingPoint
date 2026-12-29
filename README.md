# 浮点 · FloatingPoint（独立高兼容版 v2.3.2）

Windows 桌面悬浮 AI 助手（提供 **x64** 与 **ARM64** 原生安装包/便携包），面向**本地推理优先**与**管理员特权窗口穿透场景**深度重构。支持无焦点/标准双输入模式、跨 UIPI 拖拽图片与文档、Per-Monitor V2 多屏适配、系统/麦克风双源录音与分段 API 转写、自定义全局快捷键、模拟打字以及默认关闭的低完整性代码验证沙箱。

## 核心特性

- **本地模型优先，通用 5 协议引擎**：
  - 协议与预设模板彻底解耦：支持 `OpenAI Chat Completions`、`OpenAI Responses`、`Anthropic Messages`、`Gemini Native`、`Ollama Native`。
  - 内置本地推理预设并支持本机自动扫描：`Ollama`（`11434`）、`LM Studio`（`1234`）、`llama.cpp`（`8080`）、`Strata`（`8080`，兼容 OpenAI 与 Anthropic `/v1/messages`）、`vLLM / SGLang`（`8000`）。
  - 云端网关预设包含 `Vercel AI Gateway`（`https://ai-gateway.vercel.sh/v1`，完整支持 `provider/model` ID）、`OpenRouter`、`OpenAI`、`Anthropic`、`Gemini`、`DeepSeek`、`Azure OpenAI`（支持 `?api-version=` 与自定义 `api-key` Header）、`阿里云百炼`、`硅基流动`、`Groq` 与自定义网关。
  - 支持局域网 HTTP 自动绕过系统代理、自定义 HTTP Headers、自定义代理、同源 307/308 重定向、全协议思考流 + 本地内联 `<think>` 自动分流、零投毒 400/422 参数降级，以及保存与测试解耦。
  - **本地 / 云端一键快捷切换与独立记忆**：聊天框模型菜单顶部提供「本地」「云端」快捷入口，各自记住上次手动选用的模型并与启动默认模型解耦；支持勾选「本机/局域网代理转发至云端（`CloudRelay`）」防止本地反代误归类；配置页自动探测 Ollama / LM Studio 模型能力标签（`文本 · 识图 · 思考`）。
- **管理员场景全套系统级兼容**：
  - 保留 `requireAdministrator`，全局钩子打字与 `SendInput` 模拟输入均可穿透管理员窗口；同时提供**标准焦点输入模式**一键切换（原生兼容系统中文输入法与反作弊环境）。
  - 原生 `RevokeDragDrop` + `ChangeWindowMessageFilterEx` + `WM_DROPFILES` 解决 UIPI 跨特权拖拽，可直接从普通资源管理器拖入图片和文档。
  - 通过 Windows 计划任务（`Schedule.Service`，安装至 `Program Files` 并校验目录 ACL 与登录用户 SID）实现免 UAC 开机自启。
  - 全物理像素 Per-Monitor V2 DPI 定位，消除异构双屏偏移。
- **零外置依赖本地能力 & 性能瘦身**：
  - `.docx` 与纯文本/代码 100% C# 原生解析（支持 Word 打开态并发读取，零 Python 依赖）；`.pdf` 可选走低完整性沙箱调用本机 Python/`pypdf`。
  - WASAPI 系统声音 + 麦克风双源录音，自动支持 `WaveFormatExtensible` 软件重采样与磁盘流式写入；支持任意 OpenAI 兼容 `/v1/audio/transcriptions` 接口（超过 24 MB 自动分段上传）。
  - WebView2 增量 `delta` 流式渲染、KaTeX `woff2-only` 瘦身（-1.09 MB）、懒建 WPF 回退树、历史加密索引 `index.bin` 与单条删除、敏感目录内核级 `NWNR` SACL 防低完整性进程读取 DPAPI 数据。

## 安装与卸载

Release 同时提供 **x64** 与 **ARM64**（Windows 11 ARM64 原生 `.NET Framework 4.8.1` + 原生 ARM64 `WebView2Loader.dll`）两种架构：

- **推荐安装包**（`FloatingPoint-Setup-win-x64.exe` / `FloatingPoint-Setup-win-arm64.exe`）：自动提权安装至 `%ProgramFiles%\FloatingPoint`，创建桌面与开始菜单快捷方式，并注册标准“应用和功能”卸载项（支持免 UAC 开机自启）。
- **便携压缩包**（`FloatingPoint-win-x64.zip` / `FloatingPoint-win-arm64.zip`）：完整解压后运行 `浮点.exe`。
- **架构说明**：ARM64 原生版默认使用「标准焦点输入」直接对接 Windows 原生 ARM64 输入法，不包含 x64 专用的旧版内置 Rime DLL，体积更精简。
- **数据目录**：`%LOCALAPPDATA%\FloatingPoint`（右键浮点 → 其他 → 可一键导入旧版 `WinHelper` / `FloatingPoint.Public` 数据）。

## 构建与测试

在 Windows 安装 .NET Framework 4.8 与 PowerShell 7，运行：

```powershell
pwsh -File ./Package.ps1
```

默认同时构建并校验 `win-x64` 与 `win-arm64` 两个架构，产物输出在 `dist/` 目录（`FloatingPoint-Setup-win-x64.exe`、`FloatingPoint-win-x64.zip`、`FloatingPoint-Setup-win-arm64.exe`、`FloatingPoint-win-arm64.zip`、`SHA256SUMS.txt`）。
