using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AgoyRecorder.Core.FFmpeg;

/// <summary>
/// Windows ends the processes added here if this program disappears, so that a crash can never
/// leave FFmpeg recording the screen on its own.
/// </summary>
static class ProcessJob
{
    const uint KillOnJobClose = 0x2000;
    const int ExtendedLimitInformation = 9;

    // Never closed on purpose: Windows closes it when this process ends, however it ends.
    static readonly nint Job = Create();

    public static bool Add(Process process) => Job != 0 && AssignProcessToJobObject(Job, process.Handle);

    static nint Create()
    {
        nint job = CreateJobObject(0, null);
        if (job == 0) return 0;
        var limits = new ExtendedLimits { Basic = new BasicLimits { LimitFlags = KillOnJobClose } };
        return SetInformationJobObject(job, ExtendedLimitInformation, ref limits, Marshal.SizeOf<ExtendedLimits>()) ? job : 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BasicLimits
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public nuint MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass, SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct IoCounters
    {
        public ulong ReadOperations, WriteOperations, OtherOperations, ReadBytes, WriteBytes, OtherBytes;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ExtendedLimits
    {
        public BasicLimits Basic;
        public IoCounters Io;
        public nuint ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern nint CreateJobObject(nint attributes, string? name);

    [DllImport("kernel32.dll")]
    static extern bool SetInformationJobObject(nint job, int infoClass, ref ExtendedLimits info, int length);

    [DllImport("kernel32.dll")]
    static extern bool AssignProcessToJobObject(nint job, nint process);
}
