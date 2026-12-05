using System.Runtime.InteropServices;

namespace AgoyRecorder.Prototype.Video;

/// <param name="OutputIndex">Index of the monitor for FFmpeg's ddagrab (outputs of the first graphics adapter).</param>
/// <param name="Handle">Windows monitor handle, used by FFmpeg's gfxcapture.</param>
record MonitorInfo(int OutputIndex, string Name, int Left, int Top, int Width, int Height, nint Handle)
{
    public override string ToString() => $"{Name} {Width}x{Height} at {Left},{Top} (output {OutputIndex})";
}

static class Monitors
{
    /// <summary>Monitors of the first graphics adapter, ordered from left to right.</summary>
    public static List<MonitorInfo> LeftToRight()
    {
        var factoryId = typeof(IDXGIFactory1).GUID;
        Marshal.ThrowExceptionForHR(CreateDXGIFactory1(ref factoryId, out var factory));
        Marshal.ThrowExceptionForHR(factory.EnumAdapters1(0, out var adapter));

        var found = new List<MonitorInfo>();
        for (int i = 0; adapter.EnumOutputs(i, out var output) >= 0; i++)
        {
            Marshal.ThrowExceptionForHR(output.GetDesc(out var d));
            found.Add(new MonitorInfo(i, d.DeviceName.TrimStart('\\', '.'), d.Left, d.Top,
                d.Right - d.Left, d.Bottom - d.Top, d.Monitor));
        }
        return found.OrderBy(m => m.Left).ThenBy(m => m.Top).ToList();
    }

    [DllImport("dxgi.dll")]
    static extern int CreateDXGIFactory1(ref Guid riid, out IDXGIFactory1 factory);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct OutputDesc
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        public int Left, Top, Right, Bottom;
        public int AttachedToDesktop;
        public int Rotation;
        public nint Monitor;
    }

    // Only the methods used here have real signatures; the others hold their place in the COM table.
    [ComImport, Guid("770aae78-f26f-4dba-a829-253c83d1b387"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDXGIFactory1
    {
        void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();
        void EnumAdapters(); void MakeWindowAssociation(); void GetWindowAssociation();
        void CreateSwapChain(); void CreateSoftwareAdapter();
        [PreserveSig] int EnumAdapters1(int index, out IDXGIAdapter adapter);
    }

    [ComImport, Guid("2411e7e1-12ac-4ccf-bd14-9798e8534dc0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDXGIAdapter
    {
        void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();
        [PreserveSig] int EnumOutputs(int index, out IDXGIOutput output);
    }

    [ComImport, Guid("ae02eedb-c735-4690-8d52-5a8dc20213aa"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDXGIOutput
    {
        void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();
        [PreserveSig] int GetDesc(out OutputDesc desc);
    }
}
