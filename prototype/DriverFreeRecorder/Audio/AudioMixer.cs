using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using NAudio.Wave;

namespace AgoyRecorder.Prototype.Audio;

/// <summary>
/// Produces exactly one second of mixed audio for every second of the recording clock,
/// whatever the devices are doing, and writes it into FFmpeg.
/// </summary>
sealed class AudioMixer : IDisposable
{
    const int ChunkFrames = 480;                    // 10 ms
    const double LatencySeconds = 0.3;              // time allowed for packets to arrive

    readonly IReadOnlyList<AudioSource> _sources;
    readonly Stream _output;
    readonly long _startTime;
    readonly Action<string> _log;
    readonly BlockingCollection<byte[]> _queue = new();
    readonly CancellationTokenSource _stop = new();
    readonly Thread _mixThread, _writeThread, _superviseThread;
    long _frames;
    volatile bool _closeExpected;
    bool _backlogReported;

    public double SecondsProduced => Interlocked.Read(ref _frames) / (double)TimelineBuffer.Rate;
    public bool OutputBroken { get; private set; }

    public AudioMixer(IReadOnlyList<AudioSource> sources, Stream output, long startTime, Action<string> log)
    {
        _sources = sources;
        _output = output;
        _startTime = startTime;
        _log = log;
        _mixThread = new Thread(MixLoop) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "mix" };
        _writeThread = new Thread(WriteLoop) { IsBackground = true, Name = "pipe" };
        _superviseThread = new Thread(SuperviseLoop) { IsBackground = true, Name = "devices" };
    }

    /// <summary>FFmpeg is about to be told to quit, so losing the pipe is no longer a fault.</summary>
    public void ExpectClose() => _closeExpected = true;

    public void Start(Action waitForReader)
    {
        _superviseThread.Start();
        _mixThread.Start();
        _writeThread.Start(waitForReader);
    }

    // Opening a device can take a while, so it never happens on the mixing thread.
    void SuperviseLoop()
    {
        do
        {
            foreach (var source in _sources) source.Supervise();
        }
        while (!_stop.Token.WaitHandle.WaitOne(500));
    }

    void MixLoop()
    {
        var mix = new float[ChunkFrames * 2];
        var own = new float[ChunkFrames * 2];
        while (!_stop.IsCancellationRequested)
        {
            long due = (long)((Clock.Seconds(_startTime, Clock.Now()) - LatencySeconds) * TimelineBuffer.Rate);
            while (_frames + ChunkFrames <= due && !_stop.IsCancellationRequested)
            {
                Array.Clear(mix);
                foreach (var source in _sources)
                {
                    Array.Clear(own);
                    source.Peak = Math.Max(source.Peak, source.Timeline.ReadInto(own));
                    source.Stem?.Write(own);
                    for (int i = 0; i < mix.Length; i++) mix[i] += own[i];
                }
                for (int i = 0; i < mix.Length; i++) mix[i] = Math.Clamp(mix[i], -1f, 1f);
                if (!OutputBroken) _queue.Add(MemoryMarshal.AsBytes(mix.AsSpan()).ToArray());
                Interlocked.Add(ref _frames, ChunkFrames);
            }

            bool backlog = _queue.Count > 500;      // FFmpeg is more than 5 s behind
            if (backlog != _backlogReported)
            {
                _backlogReported = backlog;
                _log(backlog ? "FFmpeg is not keeping up with the audio" : "FFmpeg caught up with the audio");
            }
            Thread.Sleep(5);
        }
        _queue.CompleteAdding();
    }

    void WriteLoop(object? waitForReader)
    {
        try
        {
            ((Action)waitForReader!)();
            foreach (var chunk in _queue.GetConsumingEnumerable()) _output.Write(chunk);
        }
        catch (Exception ex)
        {
            OutputBroken = true;
            if (!_stop.IsCancellationRequested && !_closeExpected) _log("audio pipe closed: " + ex.Message);
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _mixThread.Join(2000);
        _writeThread.Join(1000);
        _superviseThread.Join(3000);
    }
}

/// <summary>Optional copy of one source, on the same timeline as the recording, for testing.</summary>
sealed class WaveFile(string path) : IDisposable
{
    readonly WaveFileWriter _writer = new(path, WaveFormat.CreateIeeeFloatWaveFormat(TimelineBuffer.Rate, 2));
    readonly object _lock = new();
    bool _closed;

    public void Write(float[] samples)
    {
        lock (_lock)
            if (!_closed) _writer.Write(MemoryMarshal.AsBytes(samples.AsSpan()));
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_closed) return;
            _closed = true;
            _writer.Dispose();
        }
    }
}
