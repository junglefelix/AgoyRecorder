using AgoyRecorder.Core.Audio;
using AgoyRecorder.Core.FFmpeg;
using AgoyRecorder.Core.Settings;
using AgoyRecorder.Core.Video;

namespace AgoyRecorder.Core.Recording;

/// <summary>What is installed and connected right now. Asked afresh for every recording.</summary>
public interface ISystemInventory
{
    FFmpegStatus CheckFFmpeg(string? configured);
    IReadOnlyList<MonitorInfo> Monitors();
    IReadOnlyList<string> Webcams(string ffmpegPath);
    IReadOnlyList<AudioDevice> AudioDevices(AudioKind kind);
}

public sealed class WindowsInventory : ISystemInventory
{
    public FFmpegStatus CheckFFmpeg(string? configured) => FFmpegLocator.Check(configured);
    public IReadOnlyList<MonitorInfo> Monitors() => Video.Monitors.LeftToRight();
    public IReadOnlyList<string> Webcams(string ffmpegPath) => Video.Webcams.List(ffmpegPath);
    public IReadOnlyList<AudioDevice> AudioDevices(AudioKind kind) => Audio.AudioDevices.List(kind);
}

/// <param name="Request">The recording to make, or null if it cannot be made.</param>
/// <param name="Warnings">Things the user should know even though recording can go ahead.</param>
/// <param name="Error">Why there is no request.</param>
public sealed record PlanResult(RecordingRequest? Request, IReadOnlyList<string> Warnings, string? Error);

/// <summary>Turns the settings into a recording, checking that everything they name is really there.</summary>
public static class RecordingPlanner
{
    public static PlanResult Plan(AppSettings settings, ISystemInventory system, string? fileName, DateTime now)
    {
        var warnings = new List<string>();
        PlanResult Fail(string error) => new(null, warnings, error);

        var ffmpeg = system.CheckFFmpeg(settings.FFmpegPath);
        if (!ffmpeg.Ok) return Fail(ffmpeg.Problem!);

        try
        {
            Directory.CreateDirectory(settings.RecordingsFolder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return Fail($"The recordings folder \"{settings.RecordingsFolder}\" cannot be used: {ex.Message}");
        }

        VideoInput video;
        if (settings.VideoKind == VideoSourceKind.Webcam)
        {
            if (settings.VideoName is not { } camera) return Fail("No webcam is selected.");
            if (!system.Webcams(ffmpeg.Path!).Contains(camera)) return Fail($"The webcam \"{camera}\" is not connected.");
            video = new WebcamVideo(camera);
        }
        else
        {
            var monitors = system.Monitors();
            if (monitors.Count == 0) return Fail("No monitor was found.");
            var monitor = monitors.FirstOrDefault(m => m.Name == settings.VideoName);
            if (monitor == null)
            {
                monitor = monitors[0];                      // the leftmost
                if (settings.VideoName != null)
                    warnings.Add($"Monitor {settings.VideoName} is not connected; recording {monitor.Name} instead.");
            }
            video = new MonitorVideo(monitor);
        }

        var audio = new List<AudioInput>();
        void Include(AudioKind kind, DeviceChoice? choice)
        {
            string what = kind == AudioKind.Computer ? "audio output" : "microphone";
            var devices = system.AudioDevices(kind);
            if (devices.Count == 0)
                warnings.Add($"No {what} was found; that part stays silent until one is connected.");
            else if (choice != null && !devices.Any(d => d.Matches(choice)))
                warnings.Add($"The {what} \"{choice.Name}\" is not connected; using the Windows default.");
            audio.Add(new AudioInput(kind, choice));
        }
        if (settings.RecordComputerAudio) Include(AudioKind.Computer, settings.ComputerDevice);
        if (settings.RecordMicrophone) Include(AudioKind.Microphone, settings.Microphone);

        return new(new RecordingRequest
        {
            FFmpegPath = ffmpeg.Path!,
            OutputPath = RecordingNames.Unique(settings.RecordingsFolder, fileName ?? RecordingNames.Default(now)),
            Video = video,
            Audio = audio,
            Fps = settings.Fps,
            Encoder = settings.Encoder,
            Quality = settings.Quality,
            AudioBitrateKbps = settings.AudioBitrateKbps,
            WebcamDelayMs = settings.WebcamDelayMs
        }, warnings, null);
    }
}
