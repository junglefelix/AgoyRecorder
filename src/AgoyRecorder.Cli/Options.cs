using AgoyRecorder.Core.Audio;
using AgoyRecorder.Core.FFmpeg;
using AgoyRecorder.Core.Recording;
using AgoyRecorder.Core.Settings;
using AgoyRecorder.Core.Video;

namespace AgoyRecorder.Cli;

sealed class Options
{
    public string? FFmpeg = DevelopmentFFmpeg();
    public string Folder = Path.Combine(Path.GetTempPath(), "AgoyRecorder-cli");
    public string? Name;
    public int? Seconds;
    public int Fps = 10;
    public VideoEncoder Encoder = VideoEncoder.H264Qsv;
    public int Monitor = 1;                     // position from the left
    public string? Webcam;
    public string Computer = "default";          // default, none, or part of a device name
    public string Mic = "default";
    public bool SyncTest;
    public bool Stems;

    public static Options Parse(string[] args)
    {
        var o = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            string Value() => ++i < args.Length ? args[i] : throw new ArgumentException($"{args[i - 1]} needs a value");
            switch (args[i])
            {
                case "--ffmpeg": o.FFmpeg = Path.GetFullPath(Value()); break;
                case "--out": o.Folder = Path.GetFullPath(Value()); break;
                case "--name": o.Name = Value(); break;
                case "--seconds": o.Seconds = int.Parse(Value()); break;
                case "--fps": o.Fps = int.Parse(Value()); break;
                case "--encoder":
                    o.Encoder = Value() switch
                    {
                        "qsv" => VideoEncoder.H264Qsv,
                        "x264" => VideoEncoder.X264,
                        var other => throw new ArgumentException($"'{other}' should be qsv or x264")
                    };
                    break;
                case "--monitor": o.Monitor = int.Parse(Value()); break;
                case "--webcam": o.Webcam = Value(); break;
                case "--computer": o.Computer = Value(); break;
                case "--mic": o.Mic = Value(); break;
                case "--synctest": o.SyncTest = true; break;
                case "--stems": o.Stems = true; break;
                default: throw new ArgumentException("unknown option " + args[i]);
            }
        }
        return o;
    }

    public MonitorInfo ChosenMonitor()
    {
        var monitors = Monitors.LeftToRight();
        return Monitor >= 1 && Monitor <= monitors.Count
            ? monitors[Monitor - 1]
            : throw new ArgumentException($"monitor {Monitor} does not exist; there are {monitors.Count}");
    }

    public AppSettings ToSettings() => new()
    {
        RecordingsFolder = Folder,
        FFmpegPath = FFmpeg,
        VideoKind = Webcam == null ? VideoSourceKind.Monitor : VideoSourceKind.Webcam,
        VideoName = Webcam ?? ChosenMonitor().Name,
        RecordComputerAudio = Computer != "none",
        RecordMicrophone = Mic != "none",
        ComputerDevice = Find(AudioKind.Computer, Computer),
        Microphone = Find(AudioKind.Microphone, Mic),
        Fps = Fps,
        Encoder = Encoder
    };

    static DeviceChoice? Find(AudioKind kind, string value) => value is "default" or "none"
        ? null
        : AudioDevices.List(kind).FirstOrDefault(d => d.Name.Contains(value, StringComparison.OrdinalIgnoreCase))?.AsChoice()
          ?? throw new ArgumentException($"no {kind.ToString().ToLowerInvariant()} device has '{value}' in its name");

    // While developing, a recent FFmpeg is kept outside the repository. AGOY_FFMPEG takes priority.
    static string? DevelopmentFFmpeg()
    {
        if (Environment.GetEnvironmentVariable(FFmpegLocator.EnvironmentVariable) != null) return null;
        string recent = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AgoyRecorder-dev", "ffmpeg-2026-12-03", "bin", "ffmpeg.exe");
        return File.Exists(recent) ? recent : null;
    }
}
