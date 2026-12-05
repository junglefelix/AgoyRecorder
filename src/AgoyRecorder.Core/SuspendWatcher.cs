using System.Runtime.InteropServices;

namespace AgoyRecorder.Core;

/// <summary>Tells the program that the computer is about to sleep.</summary>
public sealed class SuspendWatcher : IDisposable
{
    const uint DeviceNotifyCallback = 2;
    const uint Suspending = 4;

    readonly Callback _callback;            // kept alive while Windows holds the pointer
    nint _registration;

    /// <summary>False if Windows would not provide the notification.</summary>
    public bool IsActive => _registration != 0;

    /// <param name="suspending">Called on a Windows thread. Sleep waits briefly for it to return.</param>
    public SuspendWatcher(Action suspending, Action<string> log)
    {
        _callback = (_, type, _) =>
        {
            if (type != Suspending) return 0;
            log("the computer is going to sleep");
            try { suspending(); }
            catch (Exception ex) { log("while preparing for sleep: " + ex); }    // must not reach Windows
            return 0;
        };
        var parameters = new SubscribeParameters { Callback = Marshal.GetFunctionPointerForDelegate(_callback) };
        uint error = PowerRegisterSuspendResumeNotification(DeviceNotifyCallback, ref parameters, out _registration);
        if (error != 0) log($"sleep notification unavailable (error {error})");
    }

    public void Dispose()
    {
        if (_registration != 0) _ = PowerUnregisterSuspendResumeNotification(_registration);
        _registration = 0;
    }

    delegate uint Callback(nint context, uint type, nint setting);

    [StructLayout(LayoutKind.Sequential)]
    struct SubscribeParameters
    {
        public nint Callback;
        public nint Context;
    }

    [DllImport("powrprof.dll")]
    static extern uint PowerRegisterSuspendResumeNotification(uint flags, ref SubscribeParameters recipient, out nint handle);

    [DllImport("powrprof.dll")]
    static extern uint PowerUnregisterSuspendResumeNotification(nint handle);
}
