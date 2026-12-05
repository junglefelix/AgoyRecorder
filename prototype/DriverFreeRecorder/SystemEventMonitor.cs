using System.Runtime.InteropServices;

namespace AgoyRecorder.Prototype;

/// <summary>
/// Watches sleep, lock, display, lid and power notifications. The prototype logs all of them,
/// to find out which ones this laptop really sends before it goes to sleep.
/// </summary>
sealed class SystemEventMonitor : IDisposable
{
    readonly Action<string> _log;
    readonly Action _suspending;
    readonly Thread _thread;
    readonly ManualResetEventSlim _ready = new();
    Listener? _window;
    nint _suspendRegistration;
    SuspendCallback? _callback;             // kept alive while Windows holds the pointer

    public SystemEventMonitor(Action<string> log, Action suspending)
    {
        _log = log;
        _suspending = suspending;
        _thread = new Thread(Run) { IsBackground = true };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _ready.Wait(3000);
    }

    void Run()
    {
        _window = new Listener(this);
        _ = _window.Handle;

        _callback = (_, type, _) =>
        {
            Power("suspend notification", type);
            return 0;
        };
        var parameters = new SubscribeParameters { Callback = Marshal.GetFunctionPointerForDelegate(_callback) };
        uint error = PowerRegisterSuspendResumeNotification(2 /* callback */, ref parameters, out _suspendRegistration);
        if (error != 0) _log($"system: suspend notification unavailable (error {error})");

        foreach (var setting in Settings.Keys)
        {
            var id = setting;
            RegisterPowerSettingNotification(_window.Handle, ref id, 0);
        }
        WTSRegisterSessionNotification(_window.Handle, 0);
        _ready.Set();
        Application.Run();
    }

    static readonly Dictionary<Guid, string> Settings = new()
    {
        [new("6fe69556-704a-47a0-8f24-c28d936fda47")] = "display (0 off, 1 on, 2 dimmed)",
        [new("ba3e0f4d-b817-4094-a2d1-d56379e6a0f3")] = "lid (0 closed, 1 open)",
        [new("5d3e9a59-e9d5-4b00-a6bd-ff34ff516548")] = "power source (0 mains, 1 battery)",
    };

    void Power(string origin, uint type)
    {
        _log($"system: {origin}: {type switch { 4 => "SUSPENDING", 7 => "resumed", 0x12 => "resumed (automatic)", _ => "code " + type }}");
        if (type == 4) _suspending();
    }

    sealed class Listener(SystemEventMonitor owner) : Form
    {
        protected override void SetVisibleCore(bool value) => base.SetVisibleCore(false);

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x218)                       // WM_POWERBROADCAST
            {
                if ((int)m.WParam == 0x8013)          // a power setting changed
                {
                    var id = Marshal.PtrToStructure<Guid>(m.LParam);
                    if (Settings.TryGetValue(id, out var name))
                        owner._log($"system: {name} = {Marshal.ReadInt32(m.LParam, 20)}");
                }
                else owner.Power("window message", (uint)m.WParam);
            }
            else if (m.Msg == 0x2B1)                  // WM_WTSSESSION_CHANGE
            {
                int what = (int)m.WParam;
                owner._log("system: session " + what switch { 7 => "LOCKED", 8 => "UNLOCKED", _ => "event " + what });
            }
            base.WndProc(ref m);
        }
    }

    public void Dispose()
    {
        if (_suspendRegistration != 0) PowerUnregisterSuspendResumeNotification(_suspendRegistration);
        if (_window is { IsHandleCreated: true }) _window.BeginInvoke(Application.ExitThread);
        _thread.Join(2000);
    }

    delegate uint SuspendCallback(nint context, uint type, nint setting);

    [StructLayout(LayoutKind.Sequential)]
    struct SubscribeParameters { public nint Callback; public nint Context; }

    [DllImport("powrprof.dll")]
    static extern uint PowerRegisterSuspendResumeNotification(uint flags, ref SubscribeParameters recipient, out nint handle);
    [DllImport("powrprof.dll")]
    static extern uint PowerUnregisterSuspendResumeNotification(nint handle);
    [DllImport("user32.dll")]
    static extern nint RegisterPowerSettingNotification(nint window, ref Guid setting, uint flags);
    [DllImport("wtsapi32.dll")]
    static extern bool WTSRegisterSessionNotification(nint window, uint flags);
}
