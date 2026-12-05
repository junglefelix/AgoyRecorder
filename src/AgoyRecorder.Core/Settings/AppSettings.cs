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

    /// <summary>The ready-made choice the values below started from.</summary>
    public QualityPreset Preset { get; set; } = QualityPreset.Balanced;

    public VideoCodec Codec { get; set; } = VideoCodec.H264;
    public EncoderPreference Encoder { get; set; } = EncoderPreference.Automatic;
    public int Fps { get; set; } = 10;
    public EncodingSpeed Speed { get; set; } = EncodingSpeed.Normal;

    /// <summary>Taller pictures are reduced to this height; 0 keeps the size as captured.</summary>
    public int MaxHeight { get; set; }

    /// <summary>A quality level chosen by hand, or null for the preset's usual one.</summary>
    public int? Quality { get; set; }

    /// <summary>The highest value of the scale <see cref="Quality"/> was chosen on; scales differ between encoders.</summary>
    public int QualityScale { get; set; } = 51;

    public int AudioBitrateKbps { get; set; } = 160;

    /// <summary>How far a webcam's picture is moved earlier to match the sound.</summary>
    public int WebcamDelayMs { get; set; } = RecordingRequest.DefaultWebcamDelayMs;

    /// <summary>A recording is ended after this many minutes without sound; 0 never.</summary>
    public int StopAfterQuietMinutes { get; set; } = 30;

    /// <summary>System-wide keys, for example "Ctrl+Alt+R"; empty for none. The same for both switches.</summary>
    public string StartShortcut { get; set; } = "Ctrl+Alt+R";

    public string StopShortcut { get; set; } = "Ctrl+Alt+S";

    /// <summary>The note about the application staying in the tray has been shown.</summary>
    public bool TrayHintShown { get; set; }

    /// <summary>A copy that can be changed without affecting this one.</summary>
    public AppSettings Clone() => (AppSettings)MemberwiseClone();      // every property is immutable

    /// <summary>Brings values edited by hand back into a usable range.</summary>
    internal AppSettings Sanitize()
    {
        if (string.IsNullOrWhiteSpace(RecordingsFolder)) RecordingsFolder = DefaultRecordingsFolder;
        Fps = Math.Clamp(Fps, 1, 60);
        if (!Enum.IsDefined(Preset)) Preset = QualityPreset.Balanced;
        if (!Enum.IsDefined(Codec)) Codec = VideoCodec.H264;
        if (!Enum.IsDefined(Encoder)) Encoder = EncoderPreference.Automatic;
        if (!Enum.IsDefined(Speed)) Speed = EncodingSpeed.Normal;
        if (MaxHeight is < 240 or > 4320) MaxHeight = 0;
        QualityScale = Math.Clamp(QualityScale, 51, 255);
        if (Quality is { } quality) Quality = Math.Clamp(quality, 1, QualityScale);
        StopAfterQuietMinutes = Math.Clamp(StopAfterQuietMinutes, 0, 24 * 60);
        StartShortcut ??= "";
        StopShortcut ??= "";
        AudioBitrateKbps = Math.Clamp(AudioBitrateKbps, 64, 320);
        WebcamDelayMs = Math.Clamp(WebcamDelayMs, 0, 1000);
        return this;
    }
}
