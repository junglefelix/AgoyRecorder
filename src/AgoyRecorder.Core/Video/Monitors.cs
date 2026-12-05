using System.Runtime.InteropServices;

namespace AgoyRecorder.Core.Video;

/// <param name="Name">Windows device name without the prefix, for example DISPLAY2.</param>
/// <param name="Handle">Windows monitor handle, used by FFmpeg's gfxcapture.</param>
public sealed record MonitorInfo(string Name, int Left, int Top, int Width, int Height, bool IsPrimary, nint Handle)
{
    public override string ToString() => $"{Name} {Width}x{Height} at {Left},{Top}{(IsPrimary ? " (main)" : "")}";
}

public static class Monitors
{
    /// <summary>
    /// The connected monitors, ordered from left to right. Sizes are real pixels only if the
    /// calling program has declared itself per-monitor DPI aware.
    /// </summary>
    public static IReadOnlyList<MonitorInfo> LeftToRight()
    {
        var found = new List<MonitorInfo>();
        bool Add(nint monitor, nint context, nint rectangle, nint data)
        {
            var info = new MonitorInfoEx { Size = Marshal.SizeOf<MonitorInfoEx>() };
            if (GetMonitorInfo(monitor, ref info))
                found.Add(new MonitorInfo(info.Device.TrimStart('\\', '.'), info.Monitor.Left, info.Monitor.Top,
                    info.Monitor.Right - info.Monitor.Left, info.Monitor.Bottom - info.Monitor.Top,
                    (info.Flags & 1) != 0, monitor));
            return true;
        }

        EnumDisplayMonitors(0, 0, Add, 0);
        return found.OrderBy(m => m.Left).ThenBy(m => m.Top).ToList();
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MonitorInfoEx
    {
        public int Size;
        public Rect Monitor;
        public Rect Work;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }

    delegate bool MonitorCallback(nint monitor, nint context, nint rectangle, nint data);

    [DllImport("user32.dll")]
    static extern bool EnumDisplayMonitors(nint context, nint clip, MonitorCallback callback, nint data);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", CharSet = CharSet.Unicode)]
    static extern bool GetMonitorInfo(nint monitor, ref MonitorInfoEx info);
}
