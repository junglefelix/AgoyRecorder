# Driver-free recording prototype (Stage 1)

Proves that recording works without capture drivers and stays in sync. See `docs/PLAN.md`.
It is test code: the engine moves into the application in Stage 2.

FFmpeg captures a monitor and writes the MKV. This program captures computer sound and a
microphone through Windows (WASAPI), places every audio packet on one clock using its capture
timestamp, and feeds the mix to FFmpeg through a pipe.

## Run

From this folder, with the .NET 10 SDK:

```powershell
dotnet run -c Release -- devices
dotnet run -c Release -- record                          # press Q to stop
dotnet run -c Release -- record --seconds 600 --fps 30 --synctest
dotnet run -c Release -- analyze "PATH\TO\recording.mkv"
```

FFmpeg is taken from `%LOCALAPPDATA%\AgoyRecorder-dev\ffmpeg-2026-12-03` if present, otherwise
from the PATH, or from `--ffmpeg`.

Files go to `%TEMP%\AgoyPrototype` unless `--out` says otherwise. Each recording gets an
event log (`.log`) and the FFmpeg output (`.ffmpeg.log`). `--synctest` flashes a small window
and beeps every 2-3 seconds at random; `analyze` measures the gap between the two in the file.
`--stems` also writes each audio source to its own WAV file.

## Capture methods

| `--capture` | Notes |
|-------------|-------|
| `wgc` (default) | Needs an FFmpeg build newer than 2026-10-24 (`dup_frames`). Continues through a screen lock. |
| `dda` | Works with older builds. Ends the recording when the screen is locked. |

Do not add FFmpeg's `-shortest`: it holds back about 10 seconds of video while recording.
