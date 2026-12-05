using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace AgoyRecorder.Prototype.Testing;

/// <summary>Finds the flashes and beeps in a recording and reports the gap between them over time.</summary>
static partial class SyncAnalyzer
{
    public static int Run(string ffmpeg, string file)
    {
        var flashes = Flashes(ffmpeg, file, out double videoStart, out double videoEnd);
        var (beeps, audioSeconds) = Beeps(ffmpeg, file);

        Console.WriteLine($"video: {videoStart:F3} s to {videoEnd:F3} s");
        Console.WriteLine($"audio: {audioSeconds:F3} s");
        Console.WriteLine($"found {flashes.Count} flashes and {beeps.Count} beeps");

        var pairs = new List<(double At, double Offset)>();
        foreach (var flash in flashes)
        {
            var near = beeps.Where(b => Math.Abs(b - flash) < 1.5).OrderBy(b => Math.Abs(b - flash)).ToList();
            if (near.Count > 0) pairs.Add((flash, (near[0] - flash) * 1000));
        }
        if (pairs.Count < 4)
        {
            Console.WriteLine("too few matching pairs to judge synchronisation");
            return 1;
        }

        foreach (var p in pairs) Console.WriteLine($"  at {p.At,8:F2} s   beep is {p.Offset,7:F1} ms after the flash");

        int group = Math.Max(2, pairs.Count / 4);
        double first = pairs.Take(group).Average(p => p.Offset);
        double last = pairs.TakeLast(group).Average(p => p.Offset);
        Console.WriteLine($"average of first {group}: {first:F1} ms, of last {group}: {last:F1} ms, change: {last - first:F1} ms");

        // Least squares slope: drift in milliseconds per hour.
        double meanT = pairs.Average(p => p.At), meanO = pairs.Average(p => p.Offset);
        double slope = pairs.Sum(p => (p.At - meanT) * (p.Offset - meanO)) / pairs.Sum(p => Math.Pow(p.At - meanT, 2));
        Console.WriteLine($"trend: {slope * 3600:F0} ms per hour (short recordings make this rough)");
        return 0;
    }

    static List<double> Flashes(string ffmpeg, string file, out double start, out double end)
    {
        // The flash window's rectangle, relative to the recorded monitor.
        int inner = SyncTest.Size / 2, origin = SyncTest.Offset + SyncTest.Size / 4;
        var run = Start(ffmpeg, "-hide_banner", "-nostdin", "-i", file, "-an",
            "-vf", $"crop={inner}:{inner}:{origin}:{origin},scale=1:1:flags=area,format=gray,showinfo",
            "-f", "null", "-");

        var flashes = new List<double>();
        double first = double.NaN, last = 0;
        bool bright = false;
        while (run.StandardError.ReadLine() is { } line)
        {
            var m = FrameLine().Match(line);
            if (!m.Success) continue;
            double t = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            int level = int.Parse(m.Groups[2].Value);
            if (double.IsNaN(first)) first = t;
            last = t;
            if (level > 200 && !bright) flashes.Add(t);
            bright = level > 200;
        }
        run.WaitForExit();
        start = first;
        end = last;
        return flashes;
    }

    static (List<double>, double) Beeps(string ffmpeg, string file)
    {
        var run = Start(ffmpeg, "-v", "error", "-nostdin", "-i", file, "-vn", "-ac", "1", "-ar", "48000", "-f", "f32le", "-");
        run.ErrorDataReceived += (_, _) => { };
        run.BeginErrorReadLine();

        const int window = 240;                     // 5 ms
        var bytes = new byte[window * 4];
        var stream = run.StandardOutput.BaseStream;
        var beeps = new List<double>();
        long index = 0, quiet = 1000;
        while (stream.ReadAtLeast(bytes, bytes.Length, false) == bytes.Length)
        {
            var s = MemoryMarshal.Cast<byte, float>(bytes);
            // Strength of the 1 kHz tone in this window.
            double re = 0, im = 0;
            for (int i = 0; i < window; i++)
            {
                double a = 2 * Math.PI * 1000 * i / 48000;
                re += s[i] * Math.Cos(a);
                im += s[i] * Math.Sin(a);
            }
            bool tone = 2 * Math.Sqrt(re * re + im * im) / window > 0.03;
            if (tone && quiet > 100) beeps.Add(index * window / 48000.0);
            quiet = tone ? 0 : quiet + 1;
            index++;
        }
        run.WaitForExit();
        return (beeps, index * window / 48000.0);
    }

    static Process Start(string ffmpeg, params string[] args)
    {
        var info = new ProcessStartInfo(ffmpeg)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var a in args) info.ArgumentList.Add(a);
        var process = Process.Start(info)!;
        if (args[^1] == "-" && args.Contains("null"))
        {
            process.OutputDataReceived += (_, _) => { };
            process.BeginOutputReadLine();
        }
        return process;
    }

    [GeneratedRegex(@"pts_time:\s*([0-9.]+).*mean:\[(\d+)\]")]
    private static partial Regex FrameLine();
}
