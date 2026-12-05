using System.Diagnostics;

namespace AgoyRecorder.Prototype;

/// <summary>
/// The one clock of a recording. It is the Windows performance counter in 100 ns units,
/// which is also what WASAPI stamps on every captured audio packet.
/// </summary>
static class Clock
{
    public const long TicksPerSecond = 10_000_000;

    public static long Now()
    {
        long raw = Stopwatch.GetTimestamp();
        return Stopwatch.Frequency == TicksPerSecond
            ? raw
            : (long)((Int128)raw * TicksPerSecond / Stopwatch.Frequency);
    }

    public static double Seconds(long from, long to) => (to - from) / (double)TicksPerSecond;
}
