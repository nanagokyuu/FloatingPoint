# 浮点 · FloatingPoint

## 桌面版 2.1.2 · 本地 / 云端配置参考

[下载桌面 ZIP](https://github.com/w2697134/FloatingPoint/releases/download/desktop-v2.1.2/FloatingPoint-Desktop-2.1.2-win-x64.zip) · [桌面源码](https://github.com/w2697134/FloatingPoint/tree/desktop-standalone) · [本地参考](https://github.com/w2697134/FloatingPoint/blob/desktop-v2.1.2/src/reference/LOCAL.md) · [云端参考](https://github.com/w2697134/FloatingPoint/blob/desktop-v2.1.2/src/reference/CLOUD.md)

需要本地按需加载、空闲 10 分钟卸载或复制参考配置，请选上面的桌面 ZIP，完整解压后运行浮点.exe。右键浮点 → 其他 → 模型管理 → 复制本地参考 / 复制云端参考。默认本机 Ollama 选原生协议，地址 http://127.0.0.1:11434/api。发消息触发加载，10 分钟只控制空闲卸载，不必另设定时任务。LM Studio 需开 JIT 和服务器；其他后端按各自能力配置。桌面版需要管理员权限，会自动验证生成的代码，仅连接可信模型。不含内置 Agent、转写引擎和模型权重。

## 以下为 main 分支 2.0.0 安装版说明

需要内置 Agent 或选装录音转写时才选 2.0.0。该版本没有桌面版的按需启动与十分钟驻留逻辑。

[给另一台电脑的 Agent 安装与验收说明](AGENT-SETUP.md) · 配置页可点「复制给 Agent」，无需附上密钥。

右键浮点 → 其他 → 模型管理，可添加、编辑或删除供应商。一次填写地址和密钥，获取列表后搜索并勾选多个模型。「全选」只影响当前搜索结果，也能手填模型 ID。保存时仅请求首选模型，其他模型在实际调用时验证。选中已保存模型，点「设为默认模型」指定启动默认。请至少保留一个可用供应商。

配置页的「测试识图」用随机数字图验证当前连接。普通聊天和 Agent 均可发送图片。只发送图片时会补上“请描述所附图片。”。云端测试可能计费。

Windows x64 桌面悬浮助手。双击浮点聊天，右键打开工具。支持截图、系统录音、文件和图片、Markdown 与公式、会话历史、模拟输入，以及可选的本机代码验证。

[下载安装包](https://github.com/w2697134/FloatingPoint/releases/download/v2.0.0/FloatingPoint-Setup.exe) · [免安装 ZIP](https://github.com/w2697134/FloatingPoint/releases/download/v2.0.0/FloatingPoint-win-x64.zip)

## 完整版 2.0

主程序含截图、录音、播放、模拟打字、识图、多供应商管理、快捷键和原生 DSH 接入。安装包不携带模型权重、外部账号或密钥。升级沿用原有 Windows 用户配置目录。普通权限即可使用，需要操作已提权窗口时可自行选择以管理员身份运行。

| 模型菜单 | 本机准备 |
| --- | --- |
| Qwen 9B · 本地 | 安装并启动 Ollama，另行运行 `ollama pull qwen3.5:9b`。已有对应 4K、8K、16K、32K 标签也可使用 |
| Flash 4.1 · 云端 | 使用官方 DeepSeek 连接或用户环境变量 DEEPSEEK_API_KEY，调用 deepseek-flash。1M 是客户端历史预算，实际容量由服务决定 |
| DSH · Flash · Agent | 安装 Node.js 与 DSH Desktop 并完成登录。自动查找桌面端或 npm 的 DSH，非标准安装可设置 FLOAT_DSH_CLI 指向受信任的 DSH bin.js |
| 普通聊天 / 自定义模型 · Agent | 使用模型管理中选定的服务商和模型 |

DSH 使用本机 ACP 进程，工作目录是 %LOCALAPPDATA%\FloatingPoint.Public\DSH-Workspace。默认使用工作区权限，支持审批、会话恢复与最高思考档位。DSH 服务及云端模型可能计费。切换到其他模式后会关闭该进程。Ollama 开启思考时，返回的思考片段保存在本机当前用户加密日志中。

## 首次使用

1. 在 Windows 10/11 x64 准备 .NET Framework 4.8 和 WebView2 Runtime。安装包未签名，按当前用户安装。使用免安装版时请完整解压。
2. 选择接口协议，填写 API URL、密钥和模型 ID。本机免鉴权服务可以留空密钥。点击「测试并保存」，收到有效正文后进入。测试会发一条简短请求，云端可能计费。
3. 点聊天输入框的模型按钮，选择普通聊天或 Agent，在供应商分组下切换模型。切换模型会保存原会话和草稿，开始新会话，不改变启动默认。旧会话继续提问时会将上下文发往当前接口。

| 协议 | API URL 示例 | 模型 ID |
| --- | --- | --- |
| OpenAI Chat Completions | https://api.openai.com/v1 | 使用账户可用的模型名 |
| DeepSeek，选 OpenAI | https://api.deepseek.com/v1 | 使用服务商模型名 |
| OpenAI Responses | https://api.openai.com/v1 | 支持图片的模型 |
| Sub2API · Responses / Chat Completions | 网关 API 地址，可带 /v1 | 使用分组允许的模型 |
| Anthropic Messages | https://api.anthropic.com/v1 | 使用 Claude 模型 ID |
| Gemini 原生 | https://generativelanguage.googleapis.com/v1beta | 不含 models/ 前缀 |
| LM Studio | http://127.0.0.1:1234/v1 | 开启本地服务后选择模型 |
| Ollama | http://127.0.0.1:11434/api | 填本机已下载的完整名称 |

首次并行查询本机 Ollama 和 LM Studio 的默认地址。两者同时可用时优先 Ollama，已保存的连接保持原样。自定义端口请改 API URL 后点「获取模型」。

云端可选 OpenAI、Anthropic、Gemini、DeepSeek、OpenRouter、阿里云百炼、硅基流动、Groq、Mistral 或自定义 OpenAI 兼容地址。密钥只在点击「获取模型」或「测试并保存」后用于对应服务。服务不支持列出模型时可手填 ID。列表出现模型不代表当前账户能调用，请以测试结果为准。

远程连接仅接受 HTTPS。使用支持流式输出的模型。兼容服务请填到版本路径，图片与思考档位取决于模型，思考初始为关，Ollama 发送 think=false，DeepSeek 官方接口发送禁用思考参数。部分云端模型没有关闭开关，仍按服务商行为运行。K 值用于选择历史消息，Ollama 同时设置 num_ctx。部分服务不返回用量。

## 快捷键

右键浮点 → 其他 → 快捷键。选择功能后，点选修饰键和主键，再点「确认」。可单项恢复默认或禁用。Esc 仍用于取消截图或停止模拟打字。

| 快捷键 | 功能 |
| --- | --- |
| Ctrl + Alt + Y | 开关聊天 |
| Ctrl + Alt + J / K | 手动截图 / 居中选框 |
| Ctrl + Alt + V | 录音控制条 |
| Ctrl + Alt + P | 模拟打字 |

若有快捷键冲突，请退出其他版本。防截屏使用 Windows 窗口保护，不能保证拦截全部捕获方式。

## 权限与隐私

- 新建图形界面连接默认开启本机代码验证，可在保存前关闭。旧连接沿用原选择，自动配置的新连接默认关闭。在右键菜单 → 其他 → 本机代码验证中可随时调整。验证使用本机 JDK、Python、GCC 或 G++，需要加入 PATH。程序限制时间、内存和输出，低完整性运行仍有风险，不适合不可信代码。
- 自定义模型 Agent 使用当前模型按约定返回命令，无需额外的 Agent 客户端。工作目录为 %LOCALAPPDATA%\FloatingPoint.Public\Workspace。默认每条 PowerShell 命令先确认，输出发回模型。单条限时 30 秒，每轮最多执行 7 次。模型不遵循命令格式时会直接显示文字。
- 工作目录不限制文件访问。命令可能读取其他目录、修改文件或访问网络。「完全访问」在当前会话跳过确认，仅在信任模型和输入时启用。请避免提交敏感信息。
- 配置使用 Windows DPAPI 在当前用户下加密，数据目录为 %LOCALAPPDATA%\FloatingPoint.Public。录音等文件保留在本机，选择附件或转写发送时会交给配置的服务。退出后删除 connection.bin 可重设连接。
- PDF 解析需要 Python 和 pypdf。首次设置可选离线转写包（约 1.63 GB，预留 2.5 GB）。也可右键浮点 → 工具 → 录音 → 下载离线转写包。自动从 Python.org、PyPI、Hugging Face 获取独立运行库及 Whisper Medium，按 src/speech.lock 校验 SHA-256。下载中断可继续，模型在本机 CPU 运行。未安装时可录音回放，已有兼容的本地 Python + faster-whisper 和 Medium 缓存也可使用。

## 构建与测试

在 Windows x64 安装 .NET Framework 4.8 和 PowerShell 7，运行 `pwsh -File ./Package.ps1`。产物在 dist 目录。测试使用本机回环模拟服务和一条 PowerShell 算术命令，不需要云端密钥。前端已预构建，修改后在 src/web 运行 `npm ci` 和 `node build.cjs`。

安装目录为 %LOCALAPPDATA%\Programs\FloatingPoint。卸载时退出程序，删除安装目录和「浮点 · 完整版」快捷方式。数据目录单独保留，清理前请备份工作文件。

第三方声明见 src/lib/Notices.txt、src/web/dist/notices.txt 及 src/native 目录内的许可文件。


## 1.4.0

- 流式显示只传递新增文字，结束时核对完整正文。思考事件用于更新状态和计时，不写入对话正文。
- 历史列表按会话缓存加密索引。旧记录首次打开时建立索引，支持搜索长对话、二次确认删除单条记录。
- 录音期间分段写入临时文件，正常停止后保存 WAV。离线包下载连接中断时自动重试。
- 安装前退出旧版浮点。升级时先检查安装文件，替换失败尝试回退。安装程序不强制终止运行中的应用。
- 开发验证可设置 FLOAT_TEST_WEB=1 和 FLOAT_TEST_COMPILER=1 额外验证 WebView2、录音转换及本机 Python。

感谢 [Nanagokyuu 的 PR #1](https://github.com/w2697134/FloatingPoint/pull/1) 提出的修复、实现与测试。本版在 1.3.1 基础上分项整合，保留多协议、图片、快捷键和原有权限控制。
