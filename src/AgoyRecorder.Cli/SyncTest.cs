using System.Runtime.InteropServices;
using AgoyRecorder.Core.Video;
using NAudio.Wave;

namespace AgoyRecorder.Cli;

/// <summary>
/// Flashes a small window on the recorded monitor and beeps at the same instant, every few seconds.
/// If sound and picture stay in step, the gap between flash and beep in the file never changes.
/// The interval is random, so that rounding to video frames averages out instead of creeping
/// slowly in one direction and looking like drift.
/// </summary>
sealed class SyncTest : IDisposable
{
    public const int Size = 240, Offset = 160;
    const int MinIntervalMs = 2000, MaxIntervalMs = 3000;

    readonly Thread _thread;
    FlashWindow? _window;

    /// <param name="elapsed">Seconds on the recording clock.</param>
    /// <param name="wholeMonitor">Flash the whole monitor, so that a camera in the room can see the light.</param>
    public SyncTest(MonitorInfo monitor, Func<double> elapsed, bool wholeMonitor, Action<string> log)
    {
        var area = wholeMonitor
            ? new Rectangle(monitor.Left, monitor.Top, monitor.Width, monitor.Height)
            : new Rectangle(monitor.Left + Offset, monitor.Top + Offset, Size, Size);
        _thread = new Thread(() =>
        {
            var beeper = new Beeper();
            using var player = new WasapiPlayerBuilder().WithLatency(50).WithEventSync().Build();
            player.Init(beeper);
            player.Play();
            _window = new FlashWindow(area);
            var timer = new System.Windows.Forms.Timer { Interval = MaxIntervalMs };
            var off = new System.Windows.Forms.Timer { Interval = 300 };
            off.Tick += (_, _) => { off.Stop(); _window.BackColor = Color.Black; _window.Refresh(); };
            timer.Tick += (_, _) =>
            {
                double asked = elapsed();
                beeper.Trigger();
                _window.BackColor = Color.White;
                _window.Refresh();
                _ = DwmFlush();                             // wait until it is on screen
                log($"sync event: asked {asked:F4} shown {elapsed():F4}");
                timer.Interval = Random.Shared.Next(MinIntervalMs, MaxIntervalMs);
                off.Start();
            };
            timer.Start();
            log($"sync test: flashing and beeping on {monitor.Name}");
            Application.Run(_window);
            player.Stop();
        }) { IsBackground = true };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    public void Dispose()
    {
        if (_window is { IsHandleCreated: true }) _window.BeginInvoke(_window.Close);
        _thread.Join(3000);
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmFlush();

    sealed class FlashWindow : Form
    {
        public FlashWindow(Rectangle bounds)
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.Black;
            Bounds = bounds;
            TopMost = true;
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= 0x08000000 | 0x00000080 | 0x00000008;   // no activate, tool window, top most
                return p;
            }
        }
    }

    /// <summary>A continuously running stream, so the delay from trigger to sound stays constant.</summary>
    sealed class Beeper : IWaveProvider
    {
        int _remaining;
        double _angle;
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

        public void Trigger() => Interlocked.Exchange(ref _remaining, 4800);     // 100 ms

        public int Read(Span<byte> buffer)
        {
            var samples = MemoryMarshal.Cast<byte, float>(buffer);
            for (int f = 0; f < samples.Length / 2; f++)
            {
                float v = 0;
                if (Volatile.Read(ref _remaining) > 0)
                {
                    Interlocked.Decrement(ref _remaining);
                    _angle += 2 * Math.PI * 1000 / 48000;
                    v = (float)(0.1 * Math.Sin(_angle));
                }
                samples[f * 2] = samples[f * 2 + 1] = v;
            }
            return buffer.Length;
        }
    }
}
