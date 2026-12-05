using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Text;
using AgoyRecorder.Prototype.Audio;
using AgoyRecorder.Prototype.Video;

namespace AgoyRecorder.Prototype;

/// <summary>FFmpeg captures the monitor and writes the MKV; this process supplies the audio through a pipe.</summary>
sealed class RecordingSession : IDisposable
{
    readonly Options _options;
    readonly MonitorInfo _monitor;
    readonly object _stopLock = new();
    readonly Queue<string> _ffmpegTail = new();
    readonly StreamWriter _eventLog, _ffmpegLog;
    readonly List<AudioSource> _sources = new();

    Process? _ffmpeg;
    NamedPipeServerStream? _pipe;
    AudioMixer? _mixer;
    long _startTime;
    bool _stopped;
    volatile bool _stopRequested;

    public string VideoPath { get; }
    public IReadOnlyList<AudioSource> Sources => _sources;
    public string FfmpegProgress { get; private set; } = "";
    public bool FfmpegDied => !_stopRequested && _ffmpeg is { HasExited: true };
    public double Elapsed => Clock.Seconds(_startTime, Clock.Now());
    public double AudioSeconds => _mixer?.SecondsProduced ?? 0;

    public RecordingSession(Options options, MonitorInfo monitor)
    {
        _options = options;
        _monitor = monitor;
        Directory.CreateDirectory(options.Folder);
        string stem = Path.Combine(options.Folder, "Rec_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"));
        VideoPath = stem + ".mkv";
        for (int n = 2; File.Exists(VideoPath); n++) VideoPath = $"{stem}_{n}.mkv";     // never overwrite
        _eventLog = new StreamWriter(Path.ChangeExtension(VideoPath, ".log")) { AutoFlush = true };
        _ffmpegLog = new StreamWriter(Path.ChangeExtension(VideoPath, ".ffmpeg.log")) { AutoFlush = true };
    }

    public void Log(string message)
    {
        string line = $"{DateTime.Now:HH:mm:ss.fff}  {message}";
        lock (_eventLog)
        {
            Console.WriteLine("\r" + line);
            try { _eventLog.WriteLine(line); } catch (ObjectDisposedException) { }
        }
    }

    public void Start()
    {
        string pipeName = "agoyproto_" + Guid.NewGuid().ToString("N");
        _pipe = new NamedPipeServerStream(pipeName, PipeDirection.Out, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous, 0, 1 << 20);

        // Both clocks are read together: audio uses the first, FFmpeg's video the second.
        _startTime = Clock.Now();
        long startWallMicroseconds = (DateTime.UtcNow - DateTime.UnixEpoch).Ticks / 10;

        if (_options.System != "none")
            _sources.Add(new AudioSource("computer", true, Preferred(_options.System), _startTime, Log));
        if (_options.Mic != "none")
            _sources.Add(new AudioSource("mic", false, Preferred(_options.Mic), _startTime, Log));
        if (_options.Stems)
            foreach (var s in _sources) s.Stem = new WaveFile(Path.ChangeExtension(VideoPath, $".{s.Label}.wav"));

        var start = new ProcessStartInfo(_options.FFmpeg)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var a in Arguments(@"\\.\pipe\" + pipeName, startWallMicroseconds)) start.ArgumentList.Add(a);
        Log($"monitor: {_monitor}");
        Log("ffmpeg " + string.Join(" ", start.ArgumentList));

        _ffmpeg = Process.Start(start) ?? throw new InvalidOperationException("FFmpeg did not start");
        new Thread(ReadFfmpegOutput) { IsBackground = true }.Start();

        _mixer = new AudioMixer(_sources, _pipe, _startTime, Log);
        _mixer.Start(() => _pipe.WaitForConnection());
    }

    static string? Preferred(string value) => value == "default" ? null : value;

    IEnumerable<string> Arguments(string pipe, long startWallMicroseconds)
    {
        string capture = _options.Capture == "dda"
            ? $"ddagrab=output_idx={_monitor.OutputIndex}:framerate={_options.Fps}"
            // dup_frames needs an FFmpeg built after 2026-10-24
            : $"gfxcapture=hmonitor={(ulong)_monitor.Handle}:max_framerate={_options.Fps}:dup_frames=1";

        // Shift the video so that its first frame sits at the real time it was taken on the audio timeline.
        string align = string.Create(CultureInfo.InvariantCulture,
            $"setpts='PTS-STARTPTS+if(eq(N,0),st(0,(RTCTIME-{startWallMicroseconds})/(TB*1000000)),ld(0))'");

        string filter = $"{capture},{align},hwdownload,format=bgra,fps={_options.Fps},format=nv12[v]";

        string[] encoder = _options.Encoder == "qsv"
            ? ["-c:v", "h264_qsv", "-global_quality", "25"]
            : ["-c:v", "libx264", "-preset", "veryfast", "-crf", "25"];

        return
        [
            "-hide_banner", "-n",
            "-probesize", "32", "-analyzeduration", "0",
            "-f", "f32le", "-ar", "48000", "-ac", "2", "-i", pipe,
            "-filter_complex", filter,
            "-map", "[v]", "-map", "0:a",
            .. encoder,
            "-c:a", "aac", "-b:a", "160k",
            VideoPath
        ];
    }

    void ReadFfmpegOutput()
    {
        var process = _ffmpeg!;
        while (process.StandardError.ReadLine() is { } line)
        {
            if (line.StartsWith("frame=")) FfmpegProgress = line;
            lock (_ffmpegTail)
            {
                _ffmpegTail.Enqueue(line);
                if (_ffmpegTail.Count > 15) _ffmpegTail.Dequeue();
            }
            try { _ffmpegLog.WriteLine(line); } catch (ObjectDisposedException) { return; }
        }
    }

    public string FfmpegLastLines()
    {
        lock (_ffmpegTail) return string.Join(Environment.NewLine, _ffmpegTail);
    }

    /// <param name="urgent">The computer is about to sleep: finish the file as fast as possible.</param>
    public void Stop(string reason, bool urgent = false)
    {
        lock (_stopLock)
        {
            if (_stopped) return;
            _stopped = true;
            _stopRequested = true;
            double stopAt = Elapsed;
            Log($"stopping ({reason}) after {stopAt:F3} s");

            // Run on briefly, so that everything up to this moment has reached FFmpeg. (FFmpeg's
            // "-shortest" is not used: it holds back up to 10 s of video while recording.)
            if (!urgent && _ffmpeg is { HasExited: false }) Thread.Sleep(1000);
            _mixer?.ExpectClose();
            AskToQuit(urgent);

            _mixer?.Dispose();
            foreach (var s in _sources)
            {
                Log($"{s.Label}: {s.Packets} packets, {s.Timeline.Snaps} jumps, {s.Timeline.LateFrames} late frames, " +
                    $"{s.Discontinuities} discontinuities, last correction {s.Timeline.CorrectionPpm:F0} ppm");
                s.Dispose();
            }
            _pipe?.Dispose();
            Log($"FFmpeg exit code {(_ffmpeg is { HasExited: true } ? _ffmpeg.ExitCode : -1)}; " +
                $"file {(File.Exists(VideoPath) ? new FileInfo(VideoPath).Length / 1024 + " KB" : "missing")}: {VideoPath}");
        }
    }

    void AskToQuit(bool urgent)
    {
        if (_ffmpeg is not { HasExited: false }) return;
        Log("asking FFmpeg to quit");
        try
        {
            _ffmpeg.StandardInput.Write('q');
            _ffmpeg.StandardInput.Flush();
        }
        catch (IOException ex) { Log("could not ask FFmpeg to quit: " + ex.Message); }

        if (!_ffmpeg.WaitForExit(urgent ? 3000 : 20000))
        {
            Log("FFmpeg did not stop in time; ending it");
            _ffmpeg.Kill();
            _ffmpeg.WaitForExit(2000);
        }
    }

    public void Dispose()
    {
        Stop("closing");
        _ffmpeg?.Dispose();
        _ffmpegLog.Dispose();
        _eventLog.Dispose();
    }
}
