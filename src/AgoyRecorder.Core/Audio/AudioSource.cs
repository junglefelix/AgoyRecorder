using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace AgoyRecorder.Core.Audio;

/// <summary>
/// One audio input: either the computer's own sound (loopback of an output device) or a microphone.
/// It survives the device disappearing: it moves to the Windows default and returns to the
/// preferred device when that comes back.
/// </summary>
sealed class AudioSource : IDisposable
{
    readonly AudioInput _input;
    readonly Action<string> _log, _warn;
    readonly MMDeviceEnumerator _devices = new();
    readonly ManualResetEventSlim _heard = new();
    readonly object _lock = new();

    WasapiRecorder? _recorder;
    string? _openId;
    volatile bool _failed;
    string? _lastProblem;
    float[] _stereo = new float[48000];
    long _origin;                           // start of the recording clock; 0 until recording begins
    float _peak;

    public string Label => _input.Kind == AudioKind.Computer ? "computer sound" : "microphone";
    public AudioKind Kind => _input.Kind;
    public TimelineBuffer Timeline { get; } = new();
    public string? DeviceName { get; private set; }
    public long Discontinuities { get; private set; }
    public long Packets { get; private set; }
    public WaveFile? Stem { get; set; }

    public AudioSource(AudioInput input, Action<string> log, Action<string> warn)
    {
        _input = input;
        _log = log;
        _warn = warn;
    }

    /// <summary>From now on, captured sound is placed on a recording clock that starts at <paramref name="origin"/>.</summary>
    public void Begin(long origin) => Interlocked.Exchange(ref _origin, origin);

    /// <summary>
    /// Waits until the open device has delivered something. Computer sound delivers nothing
    /// while nothing is playing, so only wait for microphones.
    /// </summary>
    public bool WaitForData(TimeSpan timeout) => _recorder != null && _heard.Wait(timeout);

    public void ReportLevel(float peak) => _peak = Math.Max(_peak, peak);

    /// <summary>The loudest sample since the previous call, 0 to 1.</summary>
    public float TakePeak()
    {
        float peak = _peak;
        _peak = 0;
        return peak;
    }

    /// <summary>Opens, reopens or switches the device as needed. Call this about twice a second.</summary>
    public void Supervise()
    {
        lock (_lock)
        {
            try
            {
                var wanted = ResolveDevice();
                if (wanted == null)
                {
                    if (_recorder != null) Close();
                    Report($"no {Label} device is available, recording silence");
                    return;
                }
                if (_recorder != null && !_failed && wanted.ID == _openId) return;

                string? previous = DeviceName;
                Close();
                Open(wanted);
                _lastProblem = null;
                if (Interlocked.Read(ref _origin) != 0 && previous != DeviceName)
                    _warn($"Now recording {Label} from '{DeviceName}'.");
            }
            catch (Exception ex)
            {
                Close();
                Report($"cannot open the {Label} device: {ex.Message}");
            }
        }
    }

    MMDevice? ResolveDevice()
    {
        var flow = AudioDevices.Flow(_input.Kind);
        if (_input.Device is { } choice)
        {
            var active = _devices.EnumerateAudioEndPoints(flow, DeviceState.Active).ToList();
            var preferred = active.FirstOrDefault(d => d.ID == choice.Id)
                            ?? active.FirstOrDefault(d => d.FriendlyName == choice.Name);
            if (preferred != null) return preferred;
        }
        return _devices.TryGetDefaultAudioEndpoint(flow, Role.Console, out var fallback) ? fallback : null;
    }

    void Open(MMDevice device)
    {
        WasapiRecorder recorder;
        try
        {
            // Let Windows deliver 48 kHz stereo float, using its own high quality converter.
            recorder = Build(device, WaveFormat.CreateIeeeFloatWaveFormat(TimelineBuffer.Rate, 2));
        }
        catch (Exception ex)
        {
            _log($"{Label}: Windows would not convert the format ({ex.Message}); using the device format");
            recorder = Build(device, null);
        }

        var format = recorder.WaveFormat;
        Timeline.Restart();
        _failed = false;
        _heard.Reset();
        recorder.DataAvailable += (buffer, flags, _, qpc) => OnData(format, buffer, flags, qpc);
        recorder.RecordingStopped += (_, e) =>
        {
            if (!ReferenceEquals(_recorder, recorder)) return;
            _failed = true;
            _log($"{Label}: capture stopped: {e.Exception?.Message ?? "no reason given"}");
        };
        _recorder = recorder;
        _openId = device.ID;
        DeviceName = device.FriendlyName;
        recorder.StartRecording();
        _log($"{Label}: capturing '{DeviceName}' ({format.SampleRate} Hz, {format.Channels} ch, {format.BitsPerSample} bit)");
    }

    WasapiRecorder Build(MMDevice device, WaveFormat? format)
    {
        var builder = new WasapiRecorderBuilder().WithDevice(device).WithEventSync().WithBufferLength(100);
        if (_input.Kind == AudioKind.Computer) builder.WithLoopbackCapture();
        if (format != null) builder.WithFormat(format);
        return builder.Build();
    }

    void OnData(WaveFormat format, ReadOnlySpan<byte> buffer, AudioClientBufferFlags flags, long qpc)
    {
        try
        {
            int channels = format.Channels;
            int bytesPerSample = format.BitsPerSample / 8;
            int frames = buffer.Length / format.BlockAlign;
            if (frames == 0) return;
            _heard.Set();

            if (_stereo.Length < frames * 2) _stereo = new float[frames * 2];
            var stereo = _stereo.AsSpan(0, frames * 2);

            if (flags.HasFlag(AudioClientBufferFlags.Silent))
            {
                stereo.Clear();
            }
            else
            {
                for (int f = 0; f < frames; f++)
                {
                    int offset = f * format.BlockAlign;
                    float left = Sample(buffer, offset, bytesPerSample);
                    float right = channels > 1 ? Sample(buffer, offset + bytesPerSample, bytesPerSample) : left;
                    stereo[f * 2] = left;
                    stereo[f * 2 + 1] = right;
                }
            }

            long origin = Interlocked.Read(ref _origin);
            if (origin == 0)
            {
                ReportLevel(Peak(stereo));      // not recording: only listening, for the level meters
                return;
            }

            if (flags.HasFlag(AudioClientBufferFlags.DataDiscontinuity)) Discontinuities++;
            Packets++;

            // Without a usable timestamp, assume the packet has just ended.
            long captured = flags.HasFlag(AudioClientBufferFlags.TimestampError) || qpc <= 0
                ? Clock.Now() - frames * Clock.TicksPerSecond / format.SampleRate
                : qpc;
            double position = Clock.Seconds(origin, captured) * TimelineBuffer.Rate;
            Timeline.Write(stereo, format.SampleRate, position);
        }
        catch (Exception ex)
        {
            Report($"error while reading {Label}: {ex.Message}");
        }
    }

    static float Peak(ReadOnlySpan<float> samples)
    {
        float peak = 0;
        foreach (float sample in samples) peak = Math.Max(peak, Math.Abs(sample));
        return peak;
    }

    static float Sample(ReadOnlySpan<byte> buffer, int offset, int bytes) => bytes switch
    {
        4 => MemoryMarshal.Read<float>(buffer[offset..]),     // shared mode 32 bit is floating point
        2 => MemoryMarshal.Read<short>(buffer[offset..]) / 32768f,
        3 => ((buffer[offset] << 8) | (buffer[offset + 1] << 16) | (buffer[offset + 2] << 24)) / 2147483648f,
        _ => throw new NotSupportedException($"{bytes * 8} bit audio")
    };

    void Report(string problem)
    {
        if (problem == _lastProblem) return;
        _lastProblem = problem;
        _log(problem);
        _warn(char.ToUpperInvariant(problem[0]) + problem[1..] + ".");
    }

    void Close()
    {
        var recorder = _recorder;
        _recorder = null;
        _openId = null;
        if (recorder == null) return;
        try { recorder.StopRecording(); } catch (Exception ex) { _log($"{Label}: stop: {ex.Message}"); }
        try { recorder.Dispose(); } catch (Exception ex) { _log($"{Label}: close: {ex.Message}"); }
    }

    public void Dispose()
    {
        lock (_lock) Close();
        Stem?.Dispose();
        _devices.Dispose();
    }
}
