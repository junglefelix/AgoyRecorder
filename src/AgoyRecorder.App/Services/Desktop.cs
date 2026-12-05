using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace AgoyRecorder.App.Services;

/// <summary>Small questions and requests to Windows.</summary>
static class Desktop
{
    public static void OpenFolder(string folder)
    {
        Directory.CreateDirectory(folder);
        Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true })?.Dispose();
    }

    /// <summary>Opens the folder a file is in, with the file selected.</summary>
    public static void ShowFile(string path)
    {
        if (File.Exists(path))
            Process.Start("explorer.exe", $"/select,\"{path}\"").Dispose();
        else if (Path.GetDirectoryName(path) is { } folder)
            OpenFolder(folder);
    }

    /// <summary>How long since the keyboard or mouse was last used.</summary>
    public static TimeSpan TimeSinceInput()
    {
        var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        if (!GetLastInputInfo(ref info)) return TimeSpan.Zero;
        return TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.Time));
    }

    [StructLayout(LayoutKind.Sequential)]
    struct LastInputInfo
    {
        public uint Size;
        public uint Time;
    }

    [DllImport("user32.dll")]
    static extern bool GetLastInputInfo(ref LastInputInfo info);
}
