using System.Text;
using AgoyRecorder.Cli;
using AgoyRecorder.Core;
using AgoyRecorder.Core.Audio;
using AgoyRecorder.Core.FFmpeg;
using AgoyRecorder.Core.Recording;
using AgoyRecorder.Core.Video;

Console.OutputEncoding = Encoding.UTF8;
Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);       // work in real pixels

try
{
    switch (args.FirstOrDefault())
    {
        case "devices":
            return ListDevices(Options.Parse(args[1..]));
        case "record":
            return await Record(Options.Parse(args[1..]));
        case "analyze" when args.Length >= 2:
            var status = FFmpegLocator.Check(Options.Parse(args[2..]).FFmpeg);
            if (status.Path == null) throw new ArgumentException(status.Problem);
            return SyncAnalyzer.Run(status.Path, args[1]);
        default:
            Console.WriteLine("""
                usage:
                  devices
                  record [--seconds N] [--fps 10] [--monitor N | --webcam NAME] [--codec h264|h265|av1]
                         [--encoder automatic|graphics|processor] [--quality N] [--speed fast|normal|thorough]
                         [--height N] [--quiet-minutes N]
                         [--computer default|none|NAME] [--mic default|none|NAME] [--name FILE]
                         [--synctest] [--stems] [--out FOLDER] [--ffmpeg PATH]
                  analyze FILE.mkv [--ffmpeg PATH]
                """);
            return 1;
    }
}
catch (ArgumentException ex)
{
    Console.WriteLine(ex.Message);
    return 1;
}

static int ListDevices(Options options)
{
    var monitors = Monitors.LeftToRight();
    Console.WriteLine("monitors, left to right:");
    for (int i = 0; i < monitors.Count; i++) Console.WriteLine($"  {i + 1}. {monitors[i]}");

    foreach (var (title, kind) in new[] { ("computer sound (outputs)", AudioKind.Computer), ("microphones", AudioKind.Microphone) })
    {
        Console.WriteLine(title + ":");
        foreach (var device in AudioDevices.List(kind))
            Console.WriteLine($"  {(device.IsDefault ? "*" : " ")} {device.Name}");
    }

    var ffmpeg = FFmpegLocator.Check(options.FFmpeg);
    Console.WriteLine("webcams:");
    if (ffmpeg.Path != null)
        foreach (var camera in Webcams.List(ffmpeg.Path)) Console.WriteLine("    " + camera);
    Console.WriteLine(ffmpeg.Ok ? "FFmpeg: " + ffmpeg.Path : ffmpeg.Problem);
    return ffmpeg.Ok ? 0 : 2;
}

static async Task<int> Record(Options options)
{
    var settings = options.ToSettings();
    var lines = new List<string>();
    void Log(string message)
    {
        string line = $"{DateTime.Now:HH:mm:ss.fff}  {message}";
        lock (lines)
        {
            lines.Add(line);
            Console.WriteLine(line);
        }
    }

    var inventory = new WindowsInventory();
    string? logPath = null;
    using var recorder = new Recorder(name =>
    {
        var plan = RecordingPlanner.Plan(settings, inventory, name, DateTime.Now);
        if (plan.Request is not { } request) return plan;
        logPath = Path.ChangeExtension(request.OutputPath, ".log");
        Log($"{request.Encoder.Name}, quality {options.Quality ?? request.Quality}, {request.Fps} per second");
        return plan with
        {
            Request = request with
            {
                Quality = options.Quality ?? request.Quality,
                FFmpegLogPath = Path.ChangeExtension(request.OutputPath, ".ffmpeg.log"),
                WriteStems = options.Stems
            }
        };
    }, Log);

    var finished = new TaskCompletionSource<RecordingResult>();
    recorder.Finished += result => finished.TrySetResult(result);
    recorder.QuietWarning += left => Log($"nothing to hear: stopping in {left.TotalSeconds:F0} s unless there is sound");
    using var sleep = new SuspendWatcher(recorder.StopForSleep, Log);
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; _ = recorder.StopAsync(); };

    if (options.Name != null && !recorder.TrySetName(options.Name, out var problem)) throw new ArgumentException(problem);
    if (options.Seconds is { } seconds) recorder.SetStopAfter(TimeSpan.FromSeconds(seconds));
    if (await recorder.StartAsync() is { } error)
    {
        Log("RECORDING DID NOT START: " + error);
        return 2;
    }
    Log("recording to " + recorder.CurrentFile);

    using var syncTest = options.SyncTest
        ? new SyncTest(options.ChosenMonitor(), () => recorder.Elapsed.TotalSeconds, options.Webcam != null, Log)
        : null;
    Console.WriteLine("press Q or Ctrl+C to stop");

    var lastStatus = DateTime.Now;
    while (!finished.Task.IsCompleted)
    {
        await Task.WhenAny(finished.Task, Task.Delay(200));
        if (!Console.IsInputRedirected && Console.KeyAvailable && Console.ReadKey(true).Key == ConsoleKey.Q)
            await recorder.StopAsync();
        if ((DateTime.Now - lastStatus).TotalSeconds >= 10 && recorder.Describe() is { } detail)
        {
            lastStatus = DateTime.Now;
            var levels = recorder.TakeLevels();
            Log($"t={recorder.Elapsed.TotalSeconds,6:F1} level computer {levels.Computer:F3} mic {levels.Microphone:F3} | {detail}");
        }
    }

    var done = await finished.Task;
    if (done.Note != null) Log(done.Note);
    Log(done.Error == null ? $"saved: {done.Path}" : "RECORDING FAILED: " + done.Error);
    if (logPath != null) lock (lines) File.WriteAllLines(logPath, lines);
    return done.Error == null && done.Saved ? 0 : 2;
}
