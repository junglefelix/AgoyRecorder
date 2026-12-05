using System.Text.RegularExpressions;
using AgoyRecorder.Core.FFmpeg;

namespace AgoyRecorder.Core.Video;

public static partial class Webcams
{
    /// <summary>The cameras FFmpeg can record from.</summary>
    public static IReadOnlyList<string> List(string ffmpegPath)
    {
        var run = ProcessRunner.Run(ffmpegPath, ["-hide_banner", "-list_devices", "true", "-f", "dshow", "-i", "dummy"],
            TimeSpan.FromSeconds(15));
        return ParseDeviceList(run.Lines);
    }

    internal static IReadOnlyList<string> ParseDeviceList(IEnumerable<string> lines) => lines
        .Select(line => DeviceLine().Match(line))
        .Where(m => m.Success && m.Groups["kinds"].Value.Contains("video"))
        .Select(m => m.Groups["name"].Value)
        .Where(name => name != "screen-capture-recorder")        // the old screen driver, not a camera
        .Distinct()
        .ToList();

    [GeneratedRegex("""^\[(?:dshow|in#\d+) @ [^\]]+\]\s+"(?<name>.+)"\s+\((?<kinds>[^)]*)\)\s*$""")]
    private static partial Regex DeviceLine();
}
