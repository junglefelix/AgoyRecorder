using System.Text;
using AgoyRecorder.Prototype;
using AgoyRecorder.Prototype.Testing;
using AgoyRecorder.Prototype.Video;
using NAudio.CoreAudioApi;

Console.OutputEncoding = Encoding.UTF8;
Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);       // work in real pixels

try
{
    switch (args.FirstOrDefault())
    {
        case "devices": return ListDevices();
        case "record": return Record(Options.Parse(args[1..]));
        case "analyze" when args.Length >= 2: return SyncAnalyzer.Run(Options.Parse(args[2..]).FFmpeg, args[1]);
        default:
            Console.WriteLine("""
                usage:
                  devices
                  record [--seconds N] [--fps 10] [--monitor N] [--capture wgc|dda] [--encoder qsv|x264]
                         [--system default|none|NAME] [--mic default|none|NAME]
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

static int ListDevices()
{
    var monitors = Monitors.LeftToRight();
    Console.WriteLine("monitors, left to right:");
    for (int i = 0; i < monitors.Count; i++) Console.WriteLine($"  {i + 1}. {monitors[i]}");

    using var devices = new MMDeviceEnumerator();
    foreach (var (title, flow) in new[] { ("computer sound (outputs)", DataFlow.Render), ("microphones", DataFlow.Capture) })
    {
        Console.WriteLine(title + ":");
        string? chosen = devices.TryGetDefaultAudioEndpoint(flow, Role.Console, out var d) ? d.ID : null;
        foreach (var device in devices.EnumerateAudioEndPoints(flow, DeviceState.Active))
            Console.WriteLine($"  {(device.ID == chosen ? "*" : " ")} {device.FriendlyName}");
    }
    return 0;
}

static int Record(Options options)
{
    var monitors = Monitors.LeftToRight();
    int position = options.Monitor ?? 1;
    if (position < 1 || position > monitors.Count)
        throw new ArgumentException($"monitor {position} does not exist; there are {monitors.Count}");
    var monitor = monitors[position - 1];

    using var session = new RecordingSession(options, monitor);
    using var finished = new ManualResetEventSlim();
    string? reason = null;
    void Finish(string why)
    {
        reason ??= why;
        finished.Set();
    }

    using var events = new SystemEventMonitor(session.Log, () =>
    {
        // Windows allows very little time here, so stop inside the notification itself.
        session.Stop("computer is going to sleep", urgent: true);
        Finish("sleep");
    });
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; Finish("Ctrl+C"); };

    session.Start();
    using var syncTest = options.SyncTest ? new SyncTest(monitor, () => session.Elapsed, session.Log) : null;
    Console.WriteLine("press Q or Ctrl+C to stop");

    var lastStatus = DateTime.MinValue;
    while (!finished.Wait(200))
    {
        if (session.FfmpegDied)
        {
            session.Log("RECORDING FAILED: FFmpeg ended on its own. Its last lines:");
            session.Log(Environment.NewLine + session.FfmpegLastLines());
            session.Stop("FFmpeg failed");
            return 2;
        }
        if (options.Seconds is { } limit && session.Elapsed >= limit) Finish("time limit");
        if (!Console.IsInputRedirected && Console.KeyAvailable && Console.ReadKey(true).Key == ConsoleKey.Q) Finish("Q key");

        if ((DateTime.Now - lastStatus).TotalSeconds >= 10)
        {
            lastStatus = DateTime.Now;
            var parts = session.Sources.Select(s =>
            {
                string text = $"{s.Label} level {s.Peak:F3} correction {s.Timeline.CorrectionPpm,5:F0} ppm " +
                              $"error {s.Timeline.ErrorMs,5:F1} ms jumps {s.Timeline.Snaps}";
                s.Peak = 0;
                return text;
            });
            session.Log($"t={session.Elapsed,6:F1} audio={session.AudioSeconds,6:F1} | {string.Join(" | ", parts)}");
            if (session.FfmpegProgress.Length > 0) session.Log("ffmpeg " + session.FfmpegProgress);
        }
    }

    session.Stop(reason ?? "requested");
    return 0;
}
