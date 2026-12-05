# Agoy Recorder modernization plan

**Status:** agreed on 2026-12-05. Stage 1 approved the same day. Stages 2-4 done on branch
`modernize`, waiting for the owner's review and for a try of the zip on another computer.

## Goals

- Modernize the app: current .NET, a compact and professional interface.
- Remove the dependency on third-party capture drivers.
- Fix the audio problems in long recordings, and the other known bugs.
- Add recording settings, newer codecs and system-wide keyboard shortcuts.

The app has a single user, who copies it to other computers as a zip.

## Findings

### Audio and file faults

Measured on 50 existing recordings. Some files have more than one fault.

| ID | Fault | Files | Notes |
|----|-------|-------|-------|
| A1 | Audio slowly drifts behind video | 25 | Up to about 6 s per hour. The recordings traced in the log mixed a webcam mic with computer audio, at 44.1 kHz. The computer-audio-only 48 kHz recordings traced did not drift. |
| A2 | Audio stops while video continues | 7 | In two, audio stopped within seconds of the laptop being unplugged and entering sleep (Windows Kernel-Power events). One stopped after 92 s with no such event. |
| A3 | Long gaps in audio | 2 | 37 and 8 minutes missing. |
| A4 | File cannot be opened | 4 | The MP4 was never finalized. |

### Other bugs

| ID | Bug | Where |
|----|-----|-------|
| 1 | Shows "Recording" after FFmpeg has failed; FFmpeg output is discarded. Reproduced with an unplugged headset. | `ProcessHelper.cs` |
| 2 | First launch crashes: no default FFmpeg path or video source (found by reading the code). | `MainForm.cs:73` |
| 3 | Non-English (Hebrew) device names are decoded wrongly, so those devices cannot work. | `ProcessHelper.cs` |
| 5 | Spaces in the folder or file name break recording (path not quoted). | `FFMpegHelper.cs:108`, `:133` |
| 6 | A "Stop after" timer survives a manual stop; "Will stop after" never updates. | `BackgroundRecorder2.cs` |
| 7 | Starting a recording kills every FFmpeg process on the PC. | `FFMpegHelper.cs:77` |
| 8 | Renaming without an extension, or with invalid characters, is not prevented. | `RenameRecFileForm.cs` |
| 9 | Some capture options come after the inputs, so they do not apply to the capture. | `FFMpegHelper.cs` |
| 10 | Text is clipped in the audio source dialog. | `AudioSourceForm` |
| 11 | The log grows without limit (79 MB). | `NLog.config` |
| 12 | The interface freezes for 2 s on Start. | `ProcessHelper.cs:133` |
| 13 | Devices are read only at startup; a saved screen resolution is never updated. | `MainForm.cs` |
| 14 | An existing file with the same name is overwritten silently (`-y`). | `FFMpegHelper.cs` |

Number 4 (suspected cropped screen capture) was tested and is not a bug.

### Environment (main computer)

- Intel Core Ultra 7 155H. H.264, H.265 and AV1 encoding on the graphics chip all work.
- Four monitors. The leftmost is the primary one, which is what gets recorded today.
- .NET SDKs 6, 9 and 10 are installed.
- The Windows account is not a local administrator. Commands run normally are not elevated.
- The FFmpeg build the app is configured to use supports driver-free screen capture (`ddagrab`). The 5.0 copy in `AgoyFFMpegRecorder/bin` does not.
- Visual Studio 2022 cannot target .NET 10. Use VS Code, the command line or Visual Studio 2026.

## Decisions

### Platform
- .NET 10, with the interface rewritten in WPF using the Windows 11-style theme.
- All current functions must keep working (see the checklist below).
- Delete the old `AgoyRecrder` project and unused code. Add a small test project.

### Recording
- No capture drivers. FFmpeg captures video; the app captures computer audio and microphone itself.
- Video source: one monitor (default: the leftmost) or a webcam. No area selection or all-monitors recording for now.
- Audio: computer, microphone or both, mixed into one track. Each can follow the Windows default or a specific device. Level meters show that sound is arriving.
- Output is **MKV only**, with AAC audio. No conversion to MP4.

### Codecs and settings
- H.264, H.265 and AV1. Use the graphics chip when available, the CPU otherwise.
- Default: H.264 on the graphics chip.
- Quality presets: Small file, Balanced, High quality. Balanced uses 10 fps and 160 kbps audio.
- Advanced: frame rate, CRF / quality level (applies to the selected encoder), encoding speed, downscaling, encoder, audio bitrate.

### Interface

```
┌ Agoy Recorder ──────────────── _  x ┐
│  ● Ready            00:00:00    ⚙   │
│  [        ⏺  Start recording      ] │
│  Screen      Monitor 1 (1920×1080) ▾│
│  Audio       Computer + Mic   ▮▮▮▯ ▾│
│  Stop after  Never                 ▾│
│  File name   <automatic>           ✎│
│  📁 Open recordings folder          │
└─────────────────────────────────────┘
```

- One button switches between Start and Stop.
- One tabbed Settings window replaces the menus.
- Follows the Windows light or dark theme.

### Keyboard shortcuts
- System-wide and configurable. Defaults: `Ctrl+Alt+R` to start, `Ctrl+Alt+S` to stop. The same keys for both toggle.
- The tray icon turns red while recording. No popup on start, since it could appear in the video.

### Safety behaviour
- **Sleep:** do not block it. Stop and save the recording before the PC sleeps.
- **Screen lock without sleep:** keep recording.
- **Silence:** stop after 30 minutes with both computer audio and microphone quiet, with a warning first. The time is configurable and the feature can be turned off.
- **Audio device disappears:** keep recording, switch to the Windows default device, fill the gap with silence and warn through the tray icon.
- **Errors:** show a clear message for missing FFmpeg, a missing saved device or a failed recording.
- Closing the app during a recording asks for confirmation.
- Files are named like `Rec_2026-12-05_14-30-00.mkv`. Existing files are never overwritten.

### Other computers
- One zip containing the app, the .NET runtime and FFmpeg. FFmpeg binaries are not committed to git.
- Settings are stored in the app folder, so they travel with it.
- Import the recording folder from the old `AppConfig.xml` once.

## Current functions that must keep working

- Start and stop from the main window and the tray menu.
- Computer audio only, microphone only, or both.
- Choosing a screen or webcam as the video source.
- Renaming the current or next recording.
- Opening the recordings folder.
- "Stop after" 1 minute, 1 hour or 2 hours.
- Elapsed recording time and status.
- Minimize to tray, with a one-time hint. The tray menu also offers status, open window, rename, open folder and exit.

## Stages

| Stage | Work | Done when |
|-------|------|-----------|
| 1. Prototype | Driver-free recording | The pass criteria below are met |
| 2. Core | .NET 10, bug fixes, cleanup, tests | It builds, tests pass and recording works |
| 3. Interface | New windows and tray menu | Every item in the checklist above works |
| 4. Features | Codecs, settings, shortcuts, safety behaviour, zip | The zip runs on another computer |

The old driver-based recording is removed once Stage 1 passes.

### Stage 1 pass criteria

A test recording of about 10 minutes (today's drift would show as about 1 s in that time):

- Audio length matches the recording clock within 20 ms.
- A flash-and-beep test shows no change in audio-video offset between start and end.
- It survives unplugging the microphone.
- It continues through a screen lock.
- It stops and leaves a playable file when the PC goes to sleep.

The owner unplugs the microphone, locks the screen and puts the PC to sleep during testing.

### Stage 1 results (2026-12-05)

| Criterion | Result |
|-----------|--------|
| Audio length matches the recording clock | Pass. Audio stayed 0.30 s behind the clock (a deliberate buffer) from start to end. |
| No change in audio-video offset | Pass. 10 minutes, 239 flashes and beeps: sound 25-29 ms after picture in every minute; fitted change 3 ms ± 5 ms. |
| Survives unplugging the microphone | Pass. Switched to the built-in microphone with a 1.4 s gap, and back with a 1.6 s gap. |
| Continues through a screen lock | Pass, with test beeps playing. The video shows the Windows lock screen. |
| Stops and leaves a playable file on sleep | Pass, using Start > Sleep. The file was finished 1 s after the notification. |

Findings:

- **Cause of drift (A1) confirmed:** the LifeCam VX-5000 microphone runs about 1,625 ppm fast (5.85 s per hour). Corrected, it stayed 20-26 ms (median per minute) from the computer audio for 10 minutes.
- No microphone dropouts apart from startup, unplug and replug.
- Windows sends no computer-audio data while nothing plays. Sound that begins after silence still lands in the right place.
- During the lock, Windows entered Modern Standby for 53 s without a suspend notification, and recording continued.
- A flash-and-beep test at a fixed 5 s interval showed a false 20 ms change, from rounding to video frames. The test now uses random intervals.
- **`ddagrab` ends the recording when the screen is locked** (from its source code), so it cannot meet the lock requirement.
- **`gfxcapture` in the March 2026 build stalls on a still screen.** Its `dup_frames` option, added to FFmpeg on 2026-10-24 and not in any numbered release, fixes that. The prototype uses the gyan.dev build 2026-12-03-git-979c397ce7 (checksum verified), kept in `%LOCALAPPDATA%\AgoyRecorder-dev\ffmpeg-2026-12-03`.
- The 2026-12 FFmpeg rejects `-thread_queue_size` before an input.
- FFmpeg's `-shortest` option holds back about 10 s of video; do not use it.

To fix in Stage 2:

- At the start, video begins about 0.7 s and the microphone up to 1.3 s into the recording.
- At the end, the last 0.3 s of video has no sound.

Not tested (skipped by the owner on 2026-12-05; keeping a recording going through sleep and wake-up is not important):

- A long screen lock with nothing playing.
- Sleep from closing the lid or from the idle timeout.
- Whether the built-in microphone picks up a voice. As the fallback it was nearly silent and never picked up the test beeps.

### Stage 2 results (2026-12-05)

The recording engine is now a .NET 10 library (`src/AgoyRecorder.Core`) with a command line tool and
71 unit tests. The old driver-based applications are removed; they remain in git history.

Checked by recording on the main computer:

| Check | Result |
|-------|--------|
| Screen, webcam, computer audio only, microphone only | Work |
| H.264 on the graphics chip and on the CPU | Work |
| Folder and file names with spaces | Work |
| Start of the file | Video and audio both start at 0 |
| End of the file | Audio covers everything up to the moment of stopping; video runs 0.25-0.5 s longer, silently |
| Old FFmpeg, missing FFmpeg, missing webcam, failing FFmpeg | Clear message, no leftover file, no stray FFmpeg process |
| Application killed during a recording | FFmpeg ends with it; the file plays up to about 2 s before the end |
| Webcam audio-video offset | Picture was 150 ms behind the sound; now corrected, median 9 ms |

Findings:

- Audio ended up to 4 s before the video, depending on the encoder: FFmpeg reads audio only as fast as
  video comes out of the encoder, and drops what it has not read when asked to quit. Stopping now
  waits until the sound has been delivered, and the CPU encoder no longer looks ahead.
- Without `-flush_packets 1`, killing a quiet recording left an empty file.
- `-stats_period` delays the quit request by up to one period.
- A killed application left FFmpeg recording on; a Windows job object now ends it.
- The webcam offset was measured only from light on the screen seen by the camera, in a dark room
  where the camera's frame rate drops (spread -52 to +61 ms). The delay is a setting.

A 30-minute recording with the flash-and-beep test (screen, computer audio and microphone):

- The file decodes without errors. Audio ends 0.45 s before video, at the moment of stopping.
- From minute 3 to 30 the microphone stayed within 1 ms of the same offset to computer audio.
  Uncorrected it would have drifted 2.9 s. In the first 3 minutes the offset was 12 ms different.
- No gaps in the microphone audio.
- It also showed that the picture could be late by 35-75 ms, different from run to run. Fixed during
  Stage 3: the screen is now captured at 30-60 frames a second and thinned out before encoding, and
  the first frame is placed by the smallest delay seen in the first 3 seconds. Measured afterwards:
  at 30 fps the picture is within 12 ms of when it appeared on screen; at 10 fps within one frame,
  18 ms late on average.

### Stage 3 results (2026-12-05)

The application is `src/AgoyRecorder.App` (WPF, Windows 11 theme, tray icon). Unit tests: 102.

Driven automatically on the main computer, 38 checks passed: start and stop from the window and the
tray menu; computer audio, microphone and webcam; "stop after"; naming the next and the current
recording, with bad names refused; minimizing to the tray; a second start bringing the first into
view; closing during a recording asking first; missing FFmpeg reported at start and on pressing
Start. Light and dark themes were checked by screenshot.

Choices made while building it:

- Level meters also work before recording, but only while the window is in front and the keyboard or
  mouse was used in the last 2 minutes: an open microphone keeps the computer from sleeping.
- Choosing the leftmost monitor is remembered as "leftmost", not as that monitor.
- "Stop after" offers 1 minute, 30 minutes, 1 hour and 2 hours.

### Stage 4 results (2026-12-05)

Added: H.264, H.265 and AV1 on a graphics chip or the processor; three presets and advanced
settings; system-wide shortcuts; ending a recording after a long quiet; a zip
(`tools/publish.ps1`, about 155 MB) with the app, .NET and FFmpeg. Unit tests: 161.

**Codecs**, final settings, two 2-minute samples of existing 1080p, 10 fps recordings. VMAF is
against the sample, which was already compressed, so compare the rows with each other.

| Encoder, quality | Meeting with screen sharing, MB/hour (VMAF) | Mostly static call, MB/hour (VMAF) | CPU cores |
|------------------|--------------------------------------------:|-----------------------------------:|----------:|
| H.264 graphics chip, 25 (default) | 112 (94.6) | 11 (96.4) | < 0.05 |
| H.265 graphics chip, 26 | 65 (93.9) | 10 (96.6) | < 0.05 |
| AV1 graphics chip, 28 | 78 (94.1) | 11 (96.3) | < 0.05 |
| H.264 processor, 27 | 313 (95.3) | 49 (96.7) | 0.4-0.7 |
| H.265 processor, 24 | 123 (95.1) | 13 (96.7) | 0.9-1.3 |
| AV1 processor, 43 | 66 (93.8) | 20 (96.8) | 0.9-1.4 |

The CPU figures for the processor encoders are for encoding alone, at 10 fps.

Recommendation for the main computer: H.264 stays the default because it plays everywhere. H.265 on
the graphics chip is worth choosing for recordings kept for oneself: about 40% smaller in meetings
at no extra load. AV1 offers nothing over it here.

Text was checked by eye on enlarged details of a generated screen video (code, a document, a slide):
readable with every encoder at the Balanced and Small file levels.

**Stopping and encoder delay.** FFmpeg takes in sound only as fast as pictures leave the encoder, so
an encoder that holds pictures back delays stopping. With the settings chosen, the wait at 10 fps was
0.4 s (H.264 graphics), 0.6-0.7 s (H.265, AV1 graphics), 0.3 s (H.264 processor), 0.9 s (H.265
processor) and 1.2 s (AV1 processor); up to 1.7 s at 5 fps. Every recording decoded without
errors, and sound covered everything up to the moment of stopping. The picture runs on, silently, for
up to 2 s beyond it.

**Silence.** A recording with the limit at 1 minute warned after 30 s, started counting again after a
4 s test tone, and ended 60 s after the tone. Sound means two seconds out of any ten above -60 dB
(computer) or -50 dB (microphone); the LifeCam in a quiet room measured -62 dB.

**Application, driven automatically:** the 38 checks of Stage 3 pass again, and 32 new ones: choosing
codec, encoder and preset; typing, removing and saving shortcuts; starting and stopping with
shortcuts while minimized; one shortcut for both; a shortcut taken by another program being
reported; the quiet warning, "Keep recording" and the automatic stop. The zip, unpacked into an empty
folder, ran with its own .NET and FFmpeg.

Choices made while building it:

- A quality level set by hand is forgotten when the codec or encoder changes, because scales differ.
- Shortcuts are released while the settings window is open, so that they can be typed into it.
- No popup when a shortcut starts a recording; the tray icon turns red.
- The quiet limit does not apply to a recording without sound.

Not tested:

- The zip on another computer (the Stage 4 criterion).
- NVIDIA and AMD encoders: this computer has neither. If one fails its trial, the processor is used.
- Long recordings with H.265 or AV1.
- How the tray notifications look.
- A shortcut pressed while a program run as administrator is in front.

## Technical approach (proven in Stage 1)

- **Video:** FFmpeg `gfxcapture` with `dup_frames` is preferred; `ddagrab` works today but ends on screen lock. The monitor is picked by desktop position. Webcams stay on `dshow`. If `gfxcapture` fails the tests, the app captures frames itself.
- **Audio:** NAudio 3 (`WasapiRecorder`) with loopback and microphone capture at 48 kHz stereo. Each packet is placed by its capture timestamp, device clock differences are corrected by gentle resampling, and the mix is piped into FFmpeg.
- **FFmpeg process:** pass arguments as a list, read output as UTF-8, report failures, manage only the app's own process.

## Risks

- The laptop uses Modern Standby, so the notice before sleep may be short or unreliable. MKV should keep the file playable even if stopping is cut off.
- Driver-free screen capture may be interrupted by a screen lock, a permission prompt or a display change (for example, undocking).
- Windows loopback capture can deliver no data during silence, so silence must be filled in.
- Graphics-chip encoders differ between computers. Detect what works and fall back to the CPU.

## Codec measurements made for planning

Two 2-minute samples of existing 1080p, 10 fps recordings, re-encoded on the main computer. Quality is the VMAF score out of 100 against the sample, which was already compressed, so compare the rows with each other.

| Encoder | Screen-share meeting, MB/hour | Mostly static call, MB/hour | CPU cores | Quality |
|---------|------------------------------:|----------------------------:|----------:|--------:|
| H.264 `ultrafast` CRF 25 (old settings) | 873 | 119 | 0.1–0.2 | 97 |
| H.264 CPU `veryfast` CRF 25 | 167 | 18 | 0.3–0.4 | 95–96 |
| H.265 CPU `fast` CRF 27 | 124 | 17 | 1.6–2.2 | 95–97 |
| AV1 CPU preset 8 CRF 35 | 118 | 28 | 1.2–1.9 | 96–97 |
| H.264 graphics chip, quality 25 | 112 | 11 | < 0.05 | 95–96 |
| H.265 graphics chip, quality 25 | 75 | 11 | < 0.05 | 94–97 |
| AV1 graphics chip, quality 30 | 60 | 9 | < 0.05 | 93–96 |

Check text sharpness by eye before fixing the default quality level. H.265 and AV1 may not play in some players, browsers or older computers.

## Working rules

- Work on a new branch. Do not merge into `main` without the owner's approval.
- The owner allowed committing and pushing Stages 2-4 without approval for each (2026-12-05).
- The Claude Code skills (`.claude/skills`, `skills-lock.json`) are part of the repository; the
  owner asked for them to be committed on 2026-12-05. Personal Claude settings are not.
- Test recordings of screen and audio are allowed. Keep them in a temporary folder and delete them afterwards.
- Ask the owner when something needs administrator rights.
