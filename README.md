# <img src="docs/onego.png" alt="" width="40" align="absmiddle"> OneGo

**指着屏幕说，一口气交代清楚。**

Point at something on your Windows desktop and say what you want changed. Paste once into the coding-agent conversation you already have. Each spoken passage comes with a timestamp and a local screenshot marked at your pointer.

[Download the Windows installer](https://github.com/nikoedwards/thisbitrighthere/releases/latest/download/ThisBit-Setup.exe) · [36-second walkthrough in Mandarin](docs/overview.zh-CN.mp4) · [简体中文](README.zh-CN.md) · [Example feedback](docs/example/feedback.md)

![A theme dropdown covers the Save button. The user's desktop and the annotated feedback appear side by side.](docs/walkthrough.gif)

## Try it

1. Install **ThisBit-Setup.exe** and open **OneGo** from Start. The app runs in your Windows system tray. Windows 10/11 x64 and .NET Framework 4.8 are required. This early release uses an unsigned installer.
2. Open **设置** (Settings). Click **下载 FFmpeg** if needed. The app can also use a Windows FFmpeg 7.1+ build on PATH with DirectShow, GDI capture, libx264 and AAC. Set your transcription service's **Base URL**, **API Key**, and **model**. For OpenAI, the defaults are `https://api.openai.com/v1` and `whisper-1`. The connection test submits one second of generated silence. **仅视频** (video only) works without a transcription service.
3. Tap **Right Alt**, point and speak, then tap it again. Wait for the copied notification and paste into an existing **local** Codex or Claude Code conversation. The agent can open the absolute image paths. If its workspace restricts access, select a folder inside that project as the session directory before recording.

Press **Esc** during recording to discard that take. The previous handoff and clipboard are preserved. If another application owns Esc, use **取消本次录制** in the tray menu. If Esc is also your start shortcut, press it again to cancel, or use the tray's start/stop command to finish and save.

The floating recorder at the bottom of the active screen shows the microphone level and elapsed time. Click **×** to cancel or **✓** to finish. Processing progress appears in the same spot, followed by a result card with preview, copy and dismiss controls. The card closes automatically after about ten seconds and stays open while hovered.

The current app UI is in Simplified Chinese. To change the shortcut, choose a preset in **快捷键**, type a single key or a combination, or click **按键录入** and press the keys. Click **保存** to apply it. Single keys include letters, numbers, Space and left/right modifiers. A letter or Space registered as a global shortcut takes over that key while the app is running. This is useful when another app already listens for Right Alt. Closing the main window keeps the app in the tray. Use the tray's **退出** to quit.

## Desktop navigation

Water Pipe groups nearby passages and processes up to two batches at a time. The progress indicator shows completed batches and the original passage count. Each batch is saved with the individual timestamps, so **重新处理** resumes after an interruption.

When a recording exceeds **60 seconds** and needs a model request, the app saves it locally and waits for **开始分析** (Start analysis). Choose **仅保存录像** (Keep recording only) to defer it to History. Change the threshold in **设置 → 输出与交付 → 长录像确认（秒）**. Video-only exports and sessions with a complete cached transcript can finish locally.

Use **暂停处理 / 继续处理** (Pause / Resume) in the progress popup or main window during analysis. Pausing blocks new model requests immediately. Requests already sent may still be billed. Resuming continues the same job.

In **设置 → 存储与清理** (Settings → Storage and cleanup), set separate retention periods for source video and screenshots. The default is **7 days** for MP4s and temporary audio, **30 days** for generated and edited PNGs. Set either value to **0** to keep that type indefinitely. Age is measured from each file's last modification. The app checks at startup, daily while running, and after settings are saved. Deletion waits while recording, processing, paused, or previewing. Existing and unprocessed recordings in the configured directory are included.

Expired media is deleted locally. Transcripts, history, and saved Markdown are retained. Links in earlier handoffs expire with their files. Copying feedback again includes only available media. Keep a separate copy or disable video expiry if you need to reprocess a recording later.

Home pairs a marked frame with its narration from the latest handoff. Copy the brief directly into the current agent chat. Open **历史记录** (History) to play, preview or reprocess a selected walkthrough. **设置** (Settings) groups recording, output and transcription options. In Preview, selecting a timestamp reveals its narration and marked frames.

The offline first-use guide shows a sample handoff. Replay it under Settings → About & Help. Switch between Handoff first and Insights first under Settings → Personalization. Both layouts offer **复制给 agent** (Copy for agent) and **预览与编辑** (Preview and edit). History has date groups, status filters and a menu per recording.

Under Insights, open **模型用量** to see locally accumulated input, output and total tokens by service and model since this release. Each dispatched call, including connection tests and retries, counts once. Missing provider usage is shown separately. Point marks show clicks or dwell locations. A drawn trail follows a deliberate sweep, loop or drag and marks its endpoint. Under Settings → Output & delivery, customize the handoff instructions. By default, the agent reads the text and screenshots first and consults only the relevant video interval when needed.

![Recent handoff in the recording workbench](docs/workbench.png)

## What gets delivered

| Output | Clipboard contents |
| --- | --- |
| Annotated screenshots + narration (default) | The contents of agent-brief.md, with all timestamped passages, up to six local marked PNG paths, and paths to the complete feedback.md and original MP4. |
| Video + narration | Timestamped text and the original MP4 in the Windows file-drop clipboard format. The receiving app chooses which format to paste. |
| Video only | MP4 file and its path as plain text. This mode skips transcription. |

Choose **copy immediately**, **review before copying**, or **fill a Codex draft**. Review lets you edit wording, remove a passage, choose a different frame by timestamp, and move a mark by clicking the image. For draft delivery, focus the intended Codex composer before your walkthrough. The app tries to restore the last seen Codex window, checks the focused editor, and pastes. You press Send. If it cannot identify the editor, it leaves the feedback on the clipboard. Full-video understanding depends on the receiving tool.

## Capture and data

- Records the Windows virtual desktop at 15 fps, the selected microphone, and timestamped pointer positions and clicks. The recording indicator shows elapsed time. System playback audio is excluded.
- To use Water Pipe, select **使用 Gemini 4 Argon** under transcription settings, enter your Water Pipe key and save. Both narrated modes send speech clips and corresponding screen frames to the model. Each passage includes its transcript and a separate, editable visual observation. The connection test sends synthetic silence and a blank image.
- Standard speech providers receive microphone audio only. Video-only mode processes the recording locally. After pasting into an agent, that client controls what it sends to its provider.
- Compatible providers implement multipart `POST /audio/transcriptions` under your Base URL. The client uses segment timestamps when available. For JSON text-only providers it aligns locally split utterances. External endpoints use HTTPS. Loopback HTTP is supported for a local server.
- The key is protected by Windows DPAPI for the current user. By default, sessions live in `%LOCALAPPDATA%\ThisBitRightHere\Sessions`. Each has a recording, session manifest, generated feedback, and, for narrated modes, a transcript. Once processing succeeds, retrying the same recording reuses its transcript. Use **重新处理** after a failure or to export the most recent recording in another mode.
- Recordings remain until you delete their session folders. Right Alt stops recording whether the walkthrough is short or long. Check that desktop apps have microphone access in Windows if device enumeration fails.

## Build and test

On x64 Windows with .NET Framework 4.8, run from PowerShell:

```powershell
.\build.ps1
.\build.ps1 -Test
```

The build uses the Windows .NET Framework C# compiler. It produces `dist\ThisBit.exe` and the per-user installer `dist\ThisBit-Setup.exe`. The tests require FFmpeg. They generate a synthetic desktop and an audio track, use a loopback transcription fixture, and verify actual MP4, PNG, Markdown and clipboard formats. The optional `dist\Checks.exe --hardware` records the desktop and microphone briefly, checks both streams, then deletes its temporary recording.

[Benchmark and acceptance cases](docs/validation.md) · [Synthetic sample recording](docs/example/walkthrough.mp4) · [MIT license](LICENSE)

The desktop client supports bring-your-own API credentials. A managed paid service is planned for a later release. FFmpeg is downloaded separately from the fixed, SHA-256-verified [imageio-ffmpeg Windows distribution](https://pypi.org/project/imageio-ffmpeg/0.6.0/#files) and retains its [upstream licensing](https://ffmpeg.org/legal.html).
