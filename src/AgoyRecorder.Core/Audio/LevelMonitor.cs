using AgoyRecorder.Core.Recording;

namespace AgoyRecorder.Core.Audio;

/// <summary>
/// Listens to the chosen sound sources without recording them, to show that sound is arriving.
/// While it exists the devices are in use, which keeps the computer from sleeping when idle,
/// so keep one only while somebody is looking.
/// </summary>
public sealed class LevelMonitor : IDisposable
{
    static readonly TimeSpan SuperviseInterval = TimeSpan.FromMilliseconds(500);

    readonly CancellationTokenSource _stop = new();
    volatile IReadOnlyList<AudioSource> _sources = [];

    /// <summary>Completes once the devices have been released.</summary>
    public Task Finished { get; }

    /// <param name="problem">Told about a device that cannot be used.</param>
    public LevelMonitor(IReadOnlyList<AudioInput> inputs, Action<string> problem)
    {
        // Opening a device can take a second or more, so everything happens in the background.
        Finished = Task.Run(() => Listen(inputs, problem));
    }

    async Task Listen(IReadOnlyList<AudioInput> inputs, Action<string> problem)
    {
        var sources = new List<AudioSource>();
        try
        {
            foreach (var input in inputs) sources.Add(new AudioSource(input, _ => { }, problem));
            _sources = sources;
            while (!_stop.IsCancellationRequested)
            {
                foreach (var source in sources) source.Supervise();
                await Task.Delay(SuperviseInterval, _stop.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
        catch (Exception ex)
        {
            problem("Cannot listen to the sound devices: " + ex.Message);
        }
        finally
        {
            _sources = [];
            foreach (var source in sources) source.Dispose();
        }
    }

    public AudioLevels TakeLevels()
    {
        float computer = 0, microphone = 0;
        foreach (var source in _sources)
        {
            if (source.Kind == AudioKind.Computer) computer = Math.Max(computer, source.TakePeak());
            else microphone = Math.Max(microphone, source.TakePeak());
        }
        return new(computer, microphone);
    }

    /// <summary>Returns at once; the devices are released shortly afterwards.</summary>
    public void Dispose() => _stop.Cancel();
}
