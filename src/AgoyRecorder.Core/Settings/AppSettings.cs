using AgoyRecorder.Core.Audio;
using AgoyRecorder.Core.Recording;

namespace AgoyRecorder.Core.Settings;

public enum VideoSourceKind { Monitor, Webcam }

public sealed class AppSettings
{
    public static string DefaultRecordingsFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "AgoyRecorder");

    public string RecordingsFolder { get; set; } = DefaultRecordingsFolder;

    /// <summary>Null to look for FFmpeg in the application folder and on the PATH.</summary>
    public string? FFmpegPath { get; set; }

    public VideoSourceKind VideoKind { get; set; }

    /// <summary>Monitor or webcam name. Null means the leftmost monitor.</summary>
    public string? VideoName { get; set; }

    public bool RecordComputerAudio { get; set; } = true;
    public bool RecordMicrophone { get; set; } = true;

    /// <summary>Null follows the Windows default.</summary>
    public DeviceChoice? ComputerDevice { get; set; }

    /// <summary>Null follows the Windows default.</summary>
    public DeviceChoice? Microphone { get; set; }

    public int Fps { get; set; } = 10;
    public VideoEncoder Encoder { get; set; } = VideoEncoder.H264Qsv;
    public int Quality { get; set; } = 25;
    public int AudioBitrateKbps { get; set; } = 160;

    /// <summary>How far a webcam's picture is moved earlier to match the sound.</summary>
    public int WebcamDelayMs { get; set; } = RecordingRequest.DefaultWebcamDelayMs;

    /// <summary>The note about the application staying in the tray has been shown.</summary>
    public bool TrayHintShown { get; set; }

    /// <summary>A copy that can be changed without affecting this one.</summary>
    public AppSettings Clone() => (AppSettings)MemberwiseClone();      // every property is immutable

    /// <summary>Brings values edited by hand back into a usable range.</summary>
    internal AppSettings Sanitize()
    {
        if (string.IsNullOrWhiteSpace(RecordingsFolder)) RecordingsFolder = DefaultRecordingsFolder;
        Fps = Math.Clamp(Fps, 1, 60);
        Quality = Math.Clamp(Quality, 1, 51);
        AudioBitrateKbps = Math.Clamp(AudioBitrateKbps, 64, 320);
        WebcamDelayMs = Math.Clamp(WebcamDelayMs, 0, 1000);
        return this;
    }
}
