# Validation

## Measured local processing

Windows 10 x64, Intel Core 7 240H, approximately 32 GB RAM, FFmpeg 7.1. The fixture is an 832 × 480 H.264 recording at 15 fps with narration and a repeated dropdown interaction. A loopback HTTP service accepts actual multipart WAV uploads, rejects unsupported verbose output, and returns deterministic text. Timings below are single runs on this machine, from opening a completed MP4 to writing the final feedback.

| Demo length | Annotated feedback | Video-only export | Distinct PNGs | PNG bytes | MP4 bytes |
| --- | ---: | ---: | ---: | ---: | ---: |
| 15 s | 619 ms | 56 ms | 5 | 177,270 | 154,136 |
| 60 s | 1,052 ms | 67 ms | 10 | 352,871 | 583,871 |
| 180 s | 2,423 ms | 67 ms | 16 | 564,723 | 1,738,821 |

The app extracts nearby frames in batches, reuses identical marked frames, and lists each distinct path once. PNG byte size and MP4 byte size measure local artifacts. Model tokenization, API fees, real transcription latency, clipboard delivery and the time to a correct agent response require separate measurements. High-resolution multi-monitor desktops can take longer. The hosted paid service is a later milestone.

To reproduce, run `tests\make-demo.ps1` and then:

```powershell
.\dist\Checks.exe --benchmark .\docs\example\walkthrough.mp4
```

## Checks in the release build

`build.ps1 -Test` exercises two targets in one sentence, pointing before/after speech, ambiguous motion, twenty normalized coordinates, Windows credential encryption, spaced paths, native ASR timestamps, text-only fallback, local clipping times, audio/video encoding, marked pixel positions, all three content outputs, clipboard formats, transcript reuse and both settings and preview window construction.

`dist\Checks.exe --hardware` separately opens the actual desktop and microphone, checks the resulting H.264 and AAC streams, and deletes that temporary recording. The sample in this repository is generated separately from synthetic graphics and narration. Codex's local image viewer was also used to inspect the sample: the first frame shows the theme selector above Save changes and the expanded menu covers the button in the second state.

## End-to-end acceptance protocol

For each row, record a human walkthrough, paste once in a local Codex conversation, and ask the agent to identify the target and intended change. Use a fresh conversation or equivalent clean context for each comparison. Score 1 only when both are correct on the first answer without another screenshot or explanation. The target is 18/20. The release's automated coordinate checks and the manual coding-agent accuracy score are separate measurements. The 20-case user study is pending.

| # | User action | Expected identification |
| ---: | --- | --- |
| 1 | Hover over the sidebar and ask to narrow it | Sidebar width |
| 2 | Hover over a tiny icon and ask to enlarge it | Correct icon |
| 3 | Point, pause briefly, then speak | Target immediately before speech |
| 4 | Speak, then move to a nearby control | Target immediately after speech |
| 5 | Point at two controls in one utterance | Both controls in order |
| 6 | Give distinct instructions in two utterances | Each instruction paired with its own target |
| 7 | Click to open a dropdown that covers Save | Before/after menu states and Save location |
| 8 | Click to close a dialog and reveal stale text | Post-dismissal text |
| 9 | Hover to reveal a tooltip | Tooltip over the correct control |
| 10 | Scroll to an error and dwell | Error after scrolling |
| 11 | Sweep across a page without a stable target | General context, no invented precise target |
| 12 | Drag a card into another column | Origin and destination, or video interval |
| 13 | Demonstrate a one-frame flicker | Correct interval in the video if PNGs miss it |
| 14 | Show an animation that stutters | Original video available to inspect cadence at capture frame rate |
| 15 | Point near the top-left screen edge | Mark inside the correct region |
| 16 | Point near the bottom-right screen edge | Mark inside the correct region |
| 17 | Point on a monitor positioned left of the primary | Correct monitor and control |
| 18 | Move between monitors with different DPI | Correct pointer alignment on both |
| 19 | Demonstrate a button in another foreground app | That app and its button |
| 20 | Correct a mistaken pointer in preview | Agent sees the edited mark and wording |

For 15, 60 and 180 seconds, compare exported image/text and full video in a client documented to accept both. Record provider, model, input resolution, upload bytes, stop-to-ready delay, first correct answer latency, real usage and charges. A client that accepts a video path but cannot inspect it should be recorded as unsupported for that route. The product goal is 5 seconds from stop to a paste-ready 60-second walkthrough on a representative setup. The loopback measurement above covers only the local benchmark.

Test all three delivery actions on Windows. For draft mode, place focus in the intended Codex composer before recording; verify the app pastes without submitting. Change focus to a search box or close the target and verify a clipboard fallback. Repeat with a shortcut claimed by another app and with an invalid speech key. The original MP4 should remain usable after a transcription failure.
