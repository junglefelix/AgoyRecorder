using System.IO.Pipes;
using AgoyRecorder.Core.Audio;
using AgoyRecorder.Core.FFmpeg;

namespace AgoyRecorder.Core.Recording;

/// <summary>FFmpeg captures the picture and writes the MKV; this program supplies the sound through a pipe.</summary>
sealed class RecordingSession(RecordingRequest request, Action<string> log) : IRecordingSession
{
    static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(20);
    static readonly TimeSpan MicrophoneTimeout = TimeSpan.FromSeconds(2);
    // The sound pipe holds little, so that what has left this program has nearly reached FFmpeg.
    const int PipeBuffer = 1 << 16;                 // 170 ms

    readonly object _stopLock = new();
    readonly List<AudioSource> _sources = [];

    FFmpegProcess? _ffmpeg;
    NamedPipeServerStream? _pipe;
    AudioMixer? _mixer;
    long _startTime;
    bool _stopped;
    volatile bool _stopRequested, _running;
    int _failureReported;

    public event Action<string>? Failed;
    public event Action<string>? Warning;

    public TimeSpan Start()
    {
        try
        {
            string pipeName = "agoyrecorder_" + Guid.NewGuid().ToString("N");
            _pipe = new NamedPipeServerStream(pipeName, PipeDirection.Out, 1, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous, 0, PipeBuffer);

            OpenAudio();

            // Both clocks are read together: sound uses the first, FFmpeg's picture the second.
            _startTime = Clock.Now();
            long startMicroseconds = (DateTime.UtcNow - DateTime.UnixEpoch).Ticks / 10;
            foreach (var source in _sources)
            {
                if (request.WriteStems)
                    source.Stem = new WaveFile(Path.ChangeExtension(request.OutputPath,
                        source.Kind == AudioKind.Computer ? ".computer.wav" : ".mic.wav"));
                source.Begin(_startTime);
            }

            _ffmpeg = new FFmpegProcess(request.FFmpegPath,
                FFmpegArguments.Build(request, @"\\.\pipe\" + pipeName, startMicroseconds),
                request.FFmpegLogPath, log, OnFFmpegExited);
            _mixer = new AudioMixer(_sources, _pipe, _pipe.WaitForConnectionAsync, _startTime, log, OnWarning);
            _mixer.Start();

            if (!_ffmpeg.WaitUntilWriting(StartTimeout))
                throw new InvalidOperationException("FFmpeg could not start recording." + Environment.NewLine + _ffmpeg.LastLines());

            _running = true;
            if (_ffmpeg.HasExited) OnFFmpegExited();
            return TimeSpan.FromSeconds(Clock.Seconds(_startTime, Clock.Now()));
        }
        catch
        {
            Stop(urgent: true);
            DeleteIfEmpty();
            throw;
        }
    }

    // Devices are opened before the clock starts, because some take a second to wake up.
    void OpenAudio()
    {
        foreach (var input in request.Audio) _sources.Add(new AudioSource(input, log, OnWarning));
        foreach (var source in _sources) source.Supervise();
        foreach (var source in _sources.Where(s => s.Kind == AudioKind.Microphone))
            if (!source.WaitForData(MicrophoneTimeout))
                log($"{source.Label}: nothing received yet; starting anyway");
    }

    void OnWarning(string message) => Warning?.Invoke(message);

    void OnFFmpegExited()
    {
        if (!_running || _stopRequested || Interlocked.Exchange(ref _failureReported, 1) != 0) return;
        Failed?.Invoke("FFmpeg stopped unexpectedly." + Environment.NewLine + _ffmpeg?.LastLines());
    }

    public void Stop(bool urgent)
    {
        lock (_stopLock)
        {
            if (_stopped) return;
            _stopped = true;
            _stopRequested = true;

            if (_ffmpeg is { HasExited: false } && _mixer != null && _running)
                WaitForSound(Clock.Seconds(_startTime, Clock.Now()), urgent);
            _mixer?.ExpectClose();
            _ffmpeg?.Quit(TimeSpan.FromSeconds(urgent ? 3 : 20));
            _mixer?.Dispose();

            foreach (var source in _sources)
            {
                log($"{source.Label}: {source.Packets} packets, {source.Timeline.Snaps} jumps, " +
                    $"{source.Timeline.LateFrames} late frames, {source.Discontinuities} discontinuities, " +
                    $"last correction {source.Timeline.CorrectionPpm:F0} ppm");
                source.Dispose();
            }
            if (_ffmpeg != null) log($"FFmpeg exit code {_ffmpeg.ExitCode?.ToString() ?? "none"}");
            _pipe?.Dispose();
        }
    }

    // FFmpeg takes in sound only as fast as pictures come out of the video encoder, and drops
    // what it has not taken when told to quit. So recording runs on until it has all the sound
    // up to the moment of stopping; a slow encoder can be several seconds behind.
    void WaitForSound(double stopAt, bool urgent)
    {
        _mixer!.Flush();
        long started = Clock.Now();
        double limit = urgent ? 1 : 15;
        while (_mixer.SecondsDelivered < stopAt && !_ffmpeg!.HasExited && Clock.Seconds(started, Clock.Now()) < limit)
            Thread.Sleep(20);
        Thread.Sleep(urgent ? 50 : 200);
        double waited = Clock.Seconds(started, Clock.Now());
        log($"sound delivered up to {_mixer.SecondsDelivered:F2} s of {stopAt:F2} s after {waited:F2} s");
    }

    void DeleteIfEmpty()
    {
        try
        {
            var file = new FileInfo(request.OutputPath);
            if (file.Exists && file.Length == 0) file.Delete();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log("could not remove the empty file: " + ex.Message);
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

    public TimeSpan QuietFor => _mixer?.Quiet ?? TimeSpan.Zero;

    public void ResetQuiet() => _mixer?.ResetQuiet();

    public string Describe()
    {
        var parts = _sources.Select(s =>
            $"{s.Label} correction {s.Timeline.CorrectionPpm,5:F0} ppm error {s.Timeline.ErrorMs,5:F1} ms jumps {s.Timeline.Snaps}");
        return $"audio={_mixer?.SecondsProduced ?? 0,6:F1} quiet={QuietFor.TotalSeconds,4:F0} | {string.Join(" | ", parts)}";
    }

    public void Dispose()
    {
        Stop(urgent: false);
        _ffmpeg?.Dispose();
    }
}
