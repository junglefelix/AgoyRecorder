using AgoyRecorder.Core.Audio;
using AgoyRecorder.Core.Recording;

namespace AgoyRecorder.App.Services;

/// <summary>
/// Keeps a level monitor open only while somebody is looking at the meters: an open microphone
/// shows in the Windows privacy indicator and keeps the computer from sleeping when left alone.
/// </summary>
sealed class IdleMeters(Action<string> log) : IDisposable
{
    static readonly TimeSpan UserAway = TimeSpan.FromMinutes(2);

    LevelMonitor? _monitor;
    IReadOnlyList<AudioInput> _inputs = [];

    /// <param name="wanted">What to listen to, or null if no meter is in view.</param>
    public AudioLevels Listen(IReadOnlyList<AudioInput>? wanted)
    {
        if (wanted == null || wanted.Count == 0 || Desktop.TimeSinceInput() > UserAway)
        {
            Stop();
            return default;
        }
        if (_monitor == null || !wanted.SequenceEqual(_inputs))
        {
            Stop();
            _inputs = wanted;
            _monitor = new LevelMonitor(wanted, log);
        }
        return _monitor.TakeLevels();
    }

    void Stop()
    {
        _monitor?.Dispose();
        _monitor = null;
    }

    public void Dispose()
    {
        var finished = _monitor?.Finished;
        Stop();
        finished?.Wait(TimeSpan.FromSeconds(3));
    }
}
