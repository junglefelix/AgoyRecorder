using AgoyRecorder.Core.Audio;
using AgoyRecorder.Core.Video;

namespace AgoyRecorder.Core.Recording;

public abstract record VideoInput;

public sealed record MonitorVideo(MonitorInfo Monitor) : VideoInput;

public sealed record WebcamVideo(string Name) : VideoInput;

/// <summary>Everything needed for one recording, with all choices already made.</summary>
public sealed record RecordingRequest
{
    public required string FFmpegPath { get; init; }
    public required string OutputPath { get; init; }
    public required VideoInput Video { get; init; }
    public IReadOnlyList<AudioInput> Audio { get; init; } = [];
    public int Fps { get; init; } = 10;
    public VideoEncoder Encoder { get; init; } = VideoEncoders.Named("h264_qsv");
    /// <summary>On the encoder's own scale; lower is sharper and larger.</summary>
    public int Quality { get; init; } = 25;
    public EncodingSpeed Speed { get; init; } = EncodingSpeed.Normal;
    /// <summary>Taller pictures are reduced to this height; 0 keeps the size as captured.</summary>
    public int MaxHeight { get; init; }
    public int AudioBitrateKbps { get; init; } = 160;

    /// <summary>End the recording after this long without anything to hear, or null never to.</summary>
    public TimeSpan? StopAfterQuiet { get; init; }

    /// <summary>How long a webcam takes to deliver a picture. It is moved earlier by this much.</summary>
    public int WebcamDelayMs { get; init; } = DefaultWebcamDelayMs;

    /// <summary>Measured on a Microsoft LifeCam VX-5000.</summary>
    public const int DefaultWebcamDelayMs = 150;

    /// <summary>Where to keep what FFmpeg prints, or null not to keep it.</summary>
    public string? FFmpegLogPath { get; init; }

    /// <summary>Also writes each audio source to its own WAV file next to the recording, for testing.</summary>
    public bool WriteStems { get; init; }
}
