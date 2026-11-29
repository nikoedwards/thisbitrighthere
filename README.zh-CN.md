# This Bit Right Here

指着 Windows 桌面上的问题，说出你想改什么。说完回到已有的 Codex 或 Claude Code 对话，粘贴一次，agent 就能按时间看到你的原话和圈出位置的截图。

[下载 Windows 安装包](https://github.com/nikoedwards/thisbitrighthere/releases/latest/download/ThisBit-Setup.exe) · [36 秒中文操作演示](docs/overview.zh-CN.mp4) · [English](README.md) · [查看示例反馈](docs/example/feedback.md)

![演示主题菜单展开后挡住保存按钮，右侧展示生成的标注截图](docs/walkthrough.gif)

## 第一次使用

1. 在 Windows 10/11 x64 上运行 **ThisBit-Setup.exe**，从开始菜单打开 **This Bit Right Here**。需要 .NET Framework 4.8，安装范围为当前用户。早期版本安装包尚未签名。
2. 打开 **设置**。若显示 **下载 FFmpeg**，点一下安装录制组件，下载约 31 MB。也可以用已加入 PATH 的 Windows FFmpeg 7.1+，需要包含 DirectShow、GDI 录屏、libx264 和 AAC。选择麦克风，填写自己服务的 **API Base URL、API Key、转写模型**。用 OpenAI 时可以保留默认 URL 和模型。**测试转写连接** 会提交一秒生成的静音音频。想先试录屏，可以选 **仅视频**，然后保存。
3. 点一下 **右 Alt**，边指边讲，再点一下结束。看到“反馈已复制”后，回到本地 agent 对话粘贴。若它只能打开项目目录中的文件，把应用的保存目录设到项目里的 `Sessions` 再录制，并把这个目录加入该项目的 Git 忽略列表。

录制中按 **Esc** 会丢弃本次录像，保留上一次交付和剪贴板内容。若 Esc 已被其他应用占用，可在托盘菜单点「取消本次录制」。如果你把 Esc 设为了开始键，再按 Esc 会取消，点托盘里的「开始 / 停止录制」可以正常保存。

录制时，当前屏幕底部的小窗显示麦克风音量和时长。点 **×** 取消，点 **✓** 完成。结束后小窗显示处理进度，再显示交付结果；可以直接预览、复制或关闭。结果提示约 10 秒后自动收起，鼠标悬停时保留。

若 Typeless 等应用占用了右 Alt，在设置的快捷键下拉框选择 **Ctrl+Shift+F8**，或点 **按键录入** 后单按并松开一个键，例如 **X**、**7**、空格或右 Ctrl，再点 **保存**。也可以输入键名或录入组合键。将字母或空格设为全局快捷键后，应用运行期间会占用这个键。主窗口关闭后会收起到系统托盘，右键托盘图标可退出。

## 窗口导航

首页展示最近一次交付中的关键画面和对应讲解，可直接点「复制给 agent」。左侧 **历史记录** 可以选中以前的演示，播放录像、预览反馈或重新处理。左下角 **设置** 分为录制、输出与交付、转写服务。反馈预览中，点击左侧的时间片段即可查看对应的原话和标注。

![交付预览](docs/workbench.png)

## 录完得到什么

| 输出内容 | 实际交付 |
| --- | --- |
| 标注截图 + 原话（默认） | 一份可粘贴的 agent-brief.md，保留全部带时间的原话，首轮最多引用 6 张标注 PNG 的本地路径。末尾指向完整图文反馈 feedback.md 和原始有声录像。 |
| 视频 + 原话 | 带时间的转写和 MP4。剪贴板同时提供 Unicode 文字与 Windows 文件列表，由接收应用选择如何粘贴。 |
| 仅视频 | MP4 文件及其文字路径，跳过转写。接收端对视频的理解能力取决于具体工具。 |

另一个独立设置决定交付动作。**自动复制** 适合连续演示。**预览后复制** 可以改字、删条目、按时间换帧、点击截图移动红圈。**填入 Codex 草稿** 适合已有对话，录制前先点一下目标对话输入框。应用会尝试恢复最近识别到的 Codex 窗口并检查输入框，由你最终发送。若窗口或输入框无法确认，结果会保留在剪贴板。

## 数据去哪儿了

- 录制范围是整个 Windows 虚拟桌面，含多个显示器，帧率 15 fps。只收所选麦克风的声音，同时记录鼠标位置和点击。录制指示条显示经过时间。
- 在「设置 → 转写服务」点「使用 Gemini 4 Argon」，填入 Water Pipe Key 并保存。两个带原话的输出模式都会把分段音频和对应的关键截图发给 Water Pipe。模型生成的画面说明单独列在原话下方，可在预览里编辑。「测试转写连接」用合成静音和空白图测试这个服务。
- 普通转写服务只接收麦克风音频。「仅视频」模式在本机完成。粘贴给 agent 后，由其客户端决定发送哪些内容。
- 服务需要兼容 Base URL 下的 `POST /audio/transcriptions`。有服务端分段时间戳时采用该时间戳；仅返回 JSON 文字时按本地讲话片段对齐。外部服务使用 HTTPS，本机服务可使用回环 HTTP 地址。
- API Key 使用当前 Windows 用户的 DPAPI 加密。默认录制目录是 `%LOCALAPPDATA%\ThisBitRightHere\Sessions`。每条录制有独立目录，保存 MP4、会话信息和生成的反馈；语音模式另存转写。处理失败后可修改配置并点 **重新处理**。已有成功转写会直接复用。
- 录像由你自行清理。找不到麦克风时，检查 Windows 麦克风隐私设置中是否允许桌面应用访问。

## 本地开发

```powershell
.\build.ps1
.\build.ps1 -Test
```

构建生成 `dist\ThisBit.exe` 和 `dist\ThisBit-Setup.exe`。测试需要 FFmpeg，用合成画面和本地测试服务验证有声录像、转写兼容、截图、标注坐标、交付格式和预览。运行 `dist\Checks.exe --hardware` 会短暂录制真实桌面和麦克风，检查音视频流后删除这段测试录像。

[性能数据与验收清单](docs/validation.md) · [示例录像](docs/example/walkthrough.mp4) · [MIT 许可证](LICENSE)

首版使用用户自带的 API。托管付费服务列入第二阶段。FFmpeg 从固定版本的 [imageio-ffmpeg Windows 分发包](https://pypi.org/project/imageio-ffmpeg/0.6.0/#files) 单独下载并验证 SHA-256，适用其[上游许可证](https://ffmpeg.org/legal.html)。
