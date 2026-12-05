using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace AgoyRecorder.Core.Audio;

/// <summary>
/// Produces exactly one second of mixed audio for every second of the recording clock,
/// whatever the devices are doing, and writes it to FFmpeg.
/// </summary>
sealed class AudioMixer : IDisposable
{
    const int ChunkFrames = 480;                    // 10 ms
    const double NormalLatency = 0.3;               // time allowed for packets to arrive
    const double FlushLatency = 0.05;               // when stopping, catch up with the picture

    readonly IReadOnlyList<AudioSource> _sources;
    readonly Stream _output;
    readonly Func<CancellationToken, Task> _waitForReader;
    readonly long _startTime;
    readonly Action<string> _log, _warn;
    readonly BlockingCollection<byte[]> _queue = new();
    readonly SilenceDetector _silence = new();
    readonly CancellationTokenSource _stop = new();
    readonly Thread _mixThread, _writeThread, _superviseThread;
    double _latency = NormalLatency;
    long _frames, _delivered;
    volatile bool _closeExpected;
    bool _backlogReported;

    public double SecondsProduced => Interlocked.Read(ref _frames) / (double)TimelineBuffer.Rate;

    /// <summary>How long no source has had anything to hear.</summary>
    public TimeSpan Quiet => _silence.Quiet;

    public void ResetQuiet() => _silence.Reset();

    /// <summary>How much sound FFmpeg has taken from the pipe, give or take the pipe's small buffer.</summary>
    public double SecondsDelivered => Interlocked.Read(ref _delivered) / (double)TimelineBuffer.Rate;

    public AudioMixer(IReadOnlyList<AudioSource> sources, Stream output, Func<CancellationToken, Task> waitForReader,
        long startTime, Action<string> log, Action<string> warn)
    {
        _sources = sources;
        _output = output;
        _waitForReader = waitForReader;
        _startTime = startTime;
        _log = log;
        _warn = warn;
        _mixThread = new Thread(MixLoop) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "mix" };
        _writeThread = new Thread(WriteLoop) { IsBackground = true, Name = "pipe" };
        _superviseThread = new Thread(SuperviseLoop) { IsBackground = true, Name = "devices" };
    }

    public void Start()
    {
        _superviseThread.Start();
        _mixThread.Start();
        _writeThread.Start();
    }

    /// <summary>The recording is ending: stop holding sound back.</summary>
    public void Flush() => Volatile.Write(ref _latency, FlushLatency);

    /// <summary>FFmpeg is about to be told to quit, so losing the pipe is no longer a fault.</summary>
    public void ExpectClose() => _closeExpected = true;

    // Opening a device can take a while, so it never happens on the mixing thread.
    void SuperviseLoop()
    {
        while (!_stop.Token.WaitHandle.WaitOne(500))
        {
            foreach (var source in _sources) source.Supervise();
        }
    }

    void MixLoop()
    {
        var mix = new float[ChunkFrames * 2];
        var own = new float[ChunkFrames * 2];
        while (!_stop.IsCancellationRequested)
        {
            long due = (long)((Clock.Seconds(_startTime, Clock.Now()) - Volatile.Read(ref _latency)) * TimelineBuffer.Rate);
            while (_frames + ChunkFrames <= due && !_stop.IsCancellationRequested)
            {
                Array.Clear(mix);
                foreach (var source in _sources)
                {
                    Array.Clear(own);
                    source.ReportLevel(source.Timeline.ReadInto(own));
                    source.Stem?.Write(own);
                    _silence.Add(source.Kind, own);
                    for (int i = 0; i < mix.Length; i++) mix[i] += own[i];
                }
                _silence.Advance(ChunkFrames);
                for (int i = 0; i < mix.Length; i++) mix[i] = Math.Clamp(mix[i], -1f, 1f);
                _queue.Add(MemoryMarshal.AsBytes(mix.AsSpan()).ToArray());
                Interlocked.Add(ref _frames, ChunkFrames);
            }

            bool backlog = _queue.Count > 500;      // FFmpeg is more than 5 s behind
            if (backlog != _backlogReported)
            {
                _backlogReported = backlog;
                if (backlog) _warn("The computer is not keeping up with the recording.");
                else _log("FFmpeg caught up with the audio");
            }
            Thread.Sleep(5);
        }
        _queue.CompleteAdding();
    }

    void WriteLoop()
    {
        try
        {
            _waitForReader(_stop.Token).GetAwaiter().GetResult();
            foreach (var chunk in _queue.GetConsumingEnumerable(_stop.Token))
            {
                _output.Write(chunk);
                Interlocked.Add(ref _delivered, ChunkFrames);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!_stop.IsCancellationRequested && !_closeExpected) _log("audio pipe closed: " + ex.Message);
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        if (_mixThread.IsAlive) _mixThread.Join(2000);
        if (_writeThread.IsAlive) _writeThread.Join(1000);
        if (_superviseThread.IsAlive) _superviseThread.Join(3000);
    }
}
