using AgoyRecorder.Core.Audio;
using AgoyRecorder.Core.FFmpeg;
using AgoyRecorder.Core.Recording;
using AgoyRecorder.Core.Video;

namespace AgoyRecorder.Tests;

/// <summary>A folder of its own for one test, removed afterwards.</summary>
sealed class TempFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("agoy-test-").FullName;

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public string Create(string name, string content = "x")
    {
        string path = File(name);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, content);
        return path;
    }

    public void Dispose() => Directory.Delete(Path, true);
}

sealed class FakeInventory : ISystemInventory
{
    public FFmpegStatus FFmpeg = new(@"C:\tools\ffmpeg.exe", null);
    public List<MonitorInfo> MonitorList = [Monitor("DISPLAY2", 0), Monitor("DISPLAY1", 1920)];
    public List<string> WebcamList = ["LifeCam"];
    public List<AudioDevice> Outputs = [new("out-1", "Speakers", true)];
    public List<AudioDevice> Microphones = [new("mic-1", "LifeCam microphone", true)];

    /// <summary>The encoders that work on the pretend computer: those of an Intel machine.</summary>
    public Func<VideoEncoder, bool> Encodes = e => e.Hardware is EncoderHardware.Intel or EncoderHardware.Processor;

    public static MonitorInfo Monitor(string name, int left) => new(name, left, 0, 1920, 1080, left == 0, left + 100);

    public FFmpegStatus CheckFFmpeg(string? configured) => FFmpeg;
    public IReadOnlyList<MonitorInfo> Monitors() => MonitorList;
    public IReadOnlyList<string> Webcams(string ffmpegPath) => WebcamList;
    public IReadOnlyList<AudioDevice> AudioDevices(AudioKind kind) => kind == AudioKind.Computer ? Outputs : Microphones;
    public bool CanEncode(string ffmpegPath, VideoEncoder encoder) => Encodes(encoder);
}

/// <summary>Time that only moves when a test says so.</summary>
sealed class FakeTime : TimeProvider
{
    long _now = 1_000_000_000;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override long GetTimestamp() => _now;
    public void Advance(TimeSpan time) => _now += time.Ticks;

    // Tests call the recorder's check themselves.
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => new NoTimer();

    sealed class NoTimer : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period) => true;
        public void Dispose() { }
        public ValueTask DisposeAsync() => default;
    }
}

sealed class FakeSession(RecordingRequest request) : IRecordingSession
{
    public static readonly TimeSpan AlreadyRecorded = TimeSpan.FromSeconds(1);

    public RecordingRequest Request => request;
    public string? StartError;
    public bool? StoppedUrgently;
    public bool Disposed;

    public event Action<string>? Failed;
    public event Action<string>? Warning;

    public TimeSpan Start()
    {
        if (StartError != null) throw new InvalidOperationException(StartError);
        File.WriteAllText(request.OutputPath, "video");
        return AlreadyRecorded;
    }

    public void Stop(bool urgent) => StoppedUrgently ??= urgent;
    public void Fail(string reason) => Failed?.Invoke(reason);
    public void Warn(string message) => Warning?.Invoke(message);
    public AudioLevels TakeLevels() => new(0.5f, 0.25f);
    public string Describe() => "fake";
    public TimeSpan QuietFor { get; set; }
    public void ResetQuiet() => QuietFor = TimeSpan.Zero;
    public void Dispose() => Disposed = true;
}
