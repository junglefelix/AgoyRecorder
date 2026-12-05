# Agoy Recorder
One-click utility that allows you to record screen with computer and microphone audio

This branch is being modernized; see [docs/PLAN.md](docs/PLAN.md).

## Requirements

- Windows 11, .NET 10 SDK to build.
- FFmpeg built after 2026-10-24, for screen capture without drivers (`gfxcapture` with
  `dup_frames`). The application looks for it in its own `ffmpeg` folder, on the `PATH`, or where
  the `AGOY_FFMPEG` environment variable points.
- No capture drivers.

## Using it

Run `AgoyRecorder.exe` (from source: `dotnet run -c Release --project src/AgoyRecorder.App`).

- **Start / Stop** with the one big button, or from the icon by the clock.
- **Screen**: a monitor (the leftmost unless you choose) or a webcam.
- **Audio**: computer sound, microphone or both. The two bars show that sound is arriving.
- **Stop after**: 1 minute to 2 hours, chosen before or during a recording.
- **File name**: automatic (`Rec_2026-12-05_14-30-00.mkv`) or your own, also during a recording.
  Existing files are never overwritten.
- Minimizing hides the window; the pacifier by the clock turns red while recording.
- The gear opens the settings: recordings folder, FFmpeg, video and audio quality, devices.

Settings (`settings.json`) and logs (`logs\`) are kept in the application's own folder.

## Layout

| Folder | Content |
|--------|---------|
| `src/AgoyRecorder.App` | The application: windows and tray icon (WPF) |
| `src/AgoyRecorder.Core` | Recording engine, settings, naming |
| `src/AgoyRecorder.Cli` | Command line tool for development and testing |
| `tests/AgoyRecorder.Tests` | Unit tests |

## Build and test

```powershell
dotnet build AgoyRecorder.slnx
dotnet test AgoyRecorder.slnx
```

## Command line

```powershell
cd src\AgoyRecorder.Cli
dotnet run -c Release -- devices
dotnet run -c Release -- record                          # press Q to stop
dotnet run -c Release -- record --seconds 600 --synctest
dotnet run -c Release -- analyze "PATH\TO\recording.mkv"
```

Files go to `%TEMP%\AgoyRecorder-cli` unless `--out` says otherwise, each with an event log and
the FFmpeg output. `--synctest` flashes a small window and beeps every 2-3 seconds at random, and
`analyze` measures the gap between the two in the file. With `--webcam` the whole monitor flashes,
so that the camera can see it. `--stems` also writes each sound source to its own WAV file.

## How recording works

FFmpeg captures the picture and writes the MKV. The application captures computer sound and the
microphone through Windows (WASAPI), places every audio packet on one clock using its capture
timestamp, corrects each device's clock by gentle resampling, and feeds the mix to FFmpeg through
a pipe.

FFmpeg options that look harmless but are not:

- `-shortest` holds back about 10 seconds of video while recording.
- `-stats_period` delays the quit request by up to one period.
- Capturing the screen at the file's own frame rate makes Windows hold a change back until the next
  capture is due, leaving the picture up to a frame late. It is captured faster and thinned out.
- Leaving out `-flush_packets 1` keeps a quiet recording in memory, so a crash loses all of it.
