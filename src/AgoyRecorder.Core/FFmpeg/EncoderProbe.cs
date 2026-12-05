using System.Collections.Concurrent;
using AgoyRecorder.Core.Recording;

namespace AgoyRecorder.Core.FFmpeg;

/// <summary>
/// Finds out by trying whether an encoder works here: FFmpeg lists encoders for graphics chips
/// whether or not the computer has them.
/// </summary>
public static class EncoderProbe
{
    // A success is remembered for as long as the FFmpeg stays the same (recognised by its date).
    // A failure is forgotten after a while, in case the trouble was passing.
    static readonly ConcurrentDictionary<(string Path, DateTime Written, string Encoder), (bool Works, long At)> Known = new();
    const long FailureRememberedMs = 5 * 60 * 1000;

    public static bool Works(string ffmpegPath, VideoEncoder encoder)
    {
        var key = (ffmpegPath, File.GetLastWriteTimeUtc(ffmpegPath), encoder.Name);
        if (Known.TryGetValue(key, out var known) &&
            (known.Works || Environment.TickCount64 - known.At < FailureRememberedMs))
            return known.Works;
        try
        {
            bool works = ProcessRunner.Run(ffmpegPath, Arguments(encoder), TimeSpan.FromSeconds(20)).ExitCode == 0;
            Known[key] = (works, Environment.TickCount64);
            return works;
        }
        catch (Exception)
        {
            return false;       // not remembered: it may only have been slow this once
        }
    }

    internal static IReadOnlyList<string> Arguments(VideoEncoder encoder) =>
    [
        "-hide_banner", "-nostdin", "-f", "lavfi", "-i", "color=c=gray:s=1280x720:r=10",
        "-frames:v", "5", "-vf", "format=nv12",
        .. encoder.Arguments(encoder.UsualQuality, EncodingSpeed.Normal),
        "-f", "null", "-"
    ];
}
