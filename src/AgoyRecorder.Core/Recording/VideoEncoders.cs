using System.Globalization;

namespace AgoyRecorder.Core.Recording;

public enum VideoCodec { H264, H265, Av1 }

/// <summary>What does the compressing: one of the graphics chips, or the processor.</summary>
public enum EncoderHardware { Intel, Nvidia, Amd, Processor }

public enum EncodingSpeed { Fast, Normal, Thorough }

/// <summary>One way of compressing the picture.</summary>
/// <param name="Name">What FFmpeg calls it.</param>
/// <param name="UsualQuality">A good quality level; lower is sharper and larger.</param>
public sealed record VideoEncoder(VideoCodec Codec, EncoderHardware Hardware, string Name,
    int LowestQuality, int HighestQuality, int UsualQuality)
{
    public bool IsGraphics => Hardware != EncoderHardware.Processor;

    /// <summary>For example "H.265 on Intel graphics".</summary>
    public string Description => $"{VideoEncoders.CodecName(Codec)} on {Hardware switch
    {
        EncoderHardware.Intel => "Intel graphics",
        EncoderHardware.Nvidia => "NVIDIA graphics",
        EncoderHardware.Amd => "AMD graphics",
        _ => "the processor"
    }}";

    internal IReadOnlyList<string> Arguments(int quality, EncodingSpeed speed)
    {
        string q = Math.Clamp(quality, LowestQuality, HighestQuality).ToString(CultureInfo.InvariantCulture);
        string Pick(string fast, string normal, string thorough) =>
            speed switch { EncodingSpeed.Fast => fast, EncodingSpeed.Thorough => thorough, _ => normal };

        // An encoder must hold few pictures back: at a few a second each one is a long time, and
        // stopping takes that long, because FFmpeg takes in sound no faster than pictures come out.
        return Hardware switch
        {
            EncoderHardware.Intel => ["-c:v", Name, "-preset", Pick("veryfast", "medium", "veryslow"), "-global_quality", q,
                "-async_depth", "1"],
            EncoderHardware.Nvidia => ["-c:v", Name, "-preset", Pick("p2", "p4", "p6"), "-rc", "vbr", "-cq", q, "-b:v", "0",
                "-delay", "0"],
            EncoderHardware.Amd => ["-c:v", Name, "-quality", Pick("speed", "balanced", "quality"), "-rc", "cqp", "-qp_i", q, "-qp_p", q,
                "-async_depth", "1"],
            _ => Codec switch
            {
                VideoCodec.H264 => ["-c:v", Name, "-preset", Pick("superfast", "veryfast", "medium"), "-crf", q,
                    "-x264-params", "sliced-threads=1:rc-lookahead=0:sync-lookahead=0"],
                VideoCodec.H265 => ["-c:v", Name, "-preset", Pick("ultrafast", "superfast", "fast"), "-crf", q,
                    "-x265-params", "rc-lookahead=4:bframes=3:b-adapt=0:frame-threads=1:log-level=error"],
                _ => ["-c:v", Name, "-preset", Pick("9", "8", "6"), "-crf", q,
                    "-svtav1-params", "lookahead=0:hierarchical-levels=2"]
            }
        };
    }
}

public static class VideoEncoders
{
    /// <summary>Every encoder known. For each codec, graphics chips come first, in the order they are tried.</summary>
    public static readonly IReadOnlyList<VideoEncoder> All =
    [
        new(VideoCodec.H264, EncoderHardware.Intel, "h264_qsv", 1, 51, 25),
        new(VideoCodec.H264, EncoderHardware.Nvidia, "h264_nvenc", 1, 51, 25),
        new(VideoCodec.H264, EncoderHardware.Amd, "h264_amf", 1, 51, 25),
        new(VideoCodec.H264, EncoderHardware.Processor, "libx264", 1, 51, 27),
        new(VideoCodec.H265, EncoderHardware.Intel, "hevc_qsv", 1, 51, 26),
        new(VideoCodec.H265, EncoderHardware.Nvidia, "hevc_nvenc", 1, 51, 27),
        new(VideoCodec.H265, EncoderHardware.Amd, "hevc_amf", 1, 51, 27),
        new(VideoCodec.H265, EncoderHardware.Processor, "libx265", 1, 51, 24),
        new(VideoCodec.Av1, EncoderHardware.Intel, "av1_qsv", 1, 51, 28),
        new(VideoCodec.Av1, EncoderHardware.Nvidia, "av1_nvenc", 1, 51, 32),
        new(VideoCodec.Av1, EncoderHardware.Amd, "av1_amf", 1, 255, 110),
        new(VideoCodec.Av1, EncoderHardware.Processor, "libsvtav1", 1, 63, 43)
    ];

    public static string CodecName(VideoCodec codec) => codec switch
    {
        VideoCodec.H264 => "H.264",
        VideoCodec.H265 => "H.265",
        _ => "AV1"
    };

    public static VideoEncoder Named(string ffmpegName) => All.First(e => e.Name == ffmpegName);
}
