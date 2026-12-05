using System.Runtime.InteropServices;

namespace AgoyRecorder.App.Services;

/// <summary>Only one copy runs. Starting it again brings the running one into view.</summary>
sealed class SingleInstance : IDisposable
{
    const string Name = @"Local\AgoyRecorder-7c1f0d2e";
    const int AnyProcess = -1;

    readonly Mutex _mutex;
    readonly EventWaitHandle _show;
    RegisteredWaitHandle? _waiting;

    SingleInstance(Mutex mutex, EventWaitHandle show)
    {
        _mutex = mutex;
        _show = show;
    }

    /// <returns>Null if another copy is already running; it has then been asked to show itself.</returns>
    public static SingleInstance? Claim()
    {
        var show = new EventWaitHandle(false, EventResetMode.AutoReset, Name + "-show");
        var mutex = new Mutex(false, Name, out bool first);
        if (first) return new SingleInstance(mutex, show);

        AllowSetForegroundWindow(AnyProcess);       // this copy may come to the front; the other may not by itself
        show.Set();
        show.Dispose();
        mutex.Dispose();
        return null;
    }

    /// <param name="show">Called on a background thread.</param>
    public void WhenAskedToShow(Action show) =>
        _waiting = ThreadPool.RegisterWaitForSingleObject(_show, (_, _) => show(), null, Timeout.Infinite, false);

    public void Dispose()
    {
        _waiting?.Unregister(null);
        _show.Dispose();
        _mutex.Dispose();
    }

    [DllImport("user32.dll")]
    static extern bool AllowSetForegroundWindow(int process);
}
