using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace AgoyRecorder.Prototype.Audio;

/// <summary>
/// One audio input: either the computer's own sound (loopback of an output device) or a microphone.
/// It survives the device disappearing: it moves to the Windows default and returns to the
/// preferred device when that comes back.
/// </summary>
sealed class AudioSource : IDisposable
{
    readonly bool _loopback;
    readonly string? _preferredName;
    readonly long _startTime;
    readonly Action<string> _log;
    readonly MMDeviceEnumerator _devices = new();
    readonly object _lock = new();

    WasapiRecorder? _recorder;
    string? _openId;
    volatile bool _failed;
    string? _lastProblem;
    float[] _stereo = new float[48000];
    WaveFile? _stem;

    public string Label { get; }
    public TimelineBuffer Timeline { get; } = new();
    public string DeviceName { get; private set; } = "(none)";
    public long Discontinuities { get; private set; }
    public long Packets { get; private set; }
    public float Peak;                      // since the last status line
    public WaveFile? Stem { get => _stem; set => _stem = value; }

    /// <param name="preferredName">Part of a device name, or null to follow the Windows default.</param>
    public AudioSource(string label, bool loopback, string? preferredName, long startTime, Action<string> log)
    {
        Label = label;
        _loopback = loopback;
        _preferredName = preferredName;
        _startTime = startTime;
        _log = log;
    }

    DataFlow Flow => _loopback ? DataFlow.Render : DataFlow.Capture;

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
                    Report("no device available, recording silence");
                    return;
                }
                if (_recorder != null && !_failed && wanted.ID == _openId) return;
                Close();
                Open(wanted);
                _lastProblem = null;
            }
            catch (Exception ex)
            {
                Close();
                Report("cannot open the device: " + ex.Message);
            }
        }
    }

    MMDevice? ResolveDevice()
    {
        if (_preferredName != null)
        {
            foreach (var device in _devices.EnumerateAudioEndPoints(Flow, DeviceState.Active))
                if (device.FriendlyName.Contains(_preferredName, StringComparison.OrdinalIgnoreCase))
                    return device;
        }
        return _devices.TryGetDefaultAudioEndpoint(Flow, Role.Console, out var fallback) ? fallback : null;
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
        if (_loopback) builder.WithLoopbackCapture();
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

            if (flags.HasFlag(AudioClientBufferFlags.DataDiscontinuity)) Discontinuities++;
            Packets++;

            // Without a usable timestamp, assume the packet has just ended.
            long captured = flags.HasFlag(AudioClientBufferFlags.TimestampError) || qpc <= 0
                ? Clock.Now() - frames * Clock.TicksPerSecond / format.SampleRate
                : qpc;
            double position = Clock.Seconds(_startTime, captured) * TimelineBuffer.Rate;
            Timeline.Write(stereo, format.SampleRate, position);
        }
        catch (Exception ex)
        {
            Report("error while reading audio: " + ex.Message);
        }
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
        _log($"{Label}: {problem}");
    }

    void Close()
    {
        var recorder = _recorder;
        _recorder = null;
        _openId = null;
        DeviceName = "(none)";
        if (recorder == null) return;
        try { recorder.StopRecording(); } catch (Exception ex) { _log($"{Label}: stop: {ex.Message}"); }
        try { recorder.Dispose(); } catch (Exception ex) { _log($"{Label}: close: {ex.Message}"); }
    }

    public void Dispose()
    {
        lock (_lock) Close();
        _stem?.Dispose();
        _devices.Dispose();
    }
}
