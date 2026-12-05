namespace AgoyRecorder.Prototype;

sealed class Options
{
    public string FFmpeg = DefaultFFmpeg();
    public string Folder = Path.Combine(Path.GetTempPath(), "AgoyPrototype");
    public int? Seconds;
    public int Fps = 10;
    public string Capture = "wgc";          // wgc or dda
    public string Encoder = "qsv";          // qsv or x264
    public int? Monitor;                    // position from the left, 1 = leftmost
    public string System = "default";       // default, none, or part of a device name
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
                case "--ffmpeg": o.FFmpeg = Value(); break;
                case "--out": o.Folder = Path.GetFullPath(Value()); break;
                case "--seconds": o.Seconds = int.Parse(Value()); break;
                case "--fps": o.Fps = int.Parse(Value()); break;
                case "--capture": o.Capture = OneOf(Value(), "dda", "wgc"); break;
                case "--encoder": o.Encoder = OneOf(Value(), "qsv", "x264"); break;
                case "--monitor": o.Monitor = int.Parse(Value()); break;
                case "--system": o.System = Value(); break;
                case "--mic": o.Mic = Value(); break;
                case "--synctest": o.SyncTest = true; break;
                case "--stems": o.Stems = true; break;
                default: throw new ArgumentException("unknown option " + args[i]);
            }
        }
        return o;
    }

    // The development copy of a recent FFmpeg, if present; otherwise whatever is on the PATH.
    static string DefaultFFmpeg()
    {
        string recent = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AgoyRecorder-dev", "ffmpeg-2026-12-03", "bin", "ffmpeg.exe");
        return File.Exists(recent) ? recent : "ffmpeg.exe";
    }

    static string OneOf(string value, params string[] allowed) =>
        allowed.Contains(value) ? value : throw new ArgumentException($"'{value}' should be one of: {string.Join(", ", allowed)}");
}
