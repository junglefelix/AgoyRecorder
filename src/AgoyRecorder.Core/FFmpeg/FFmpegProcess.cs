using System.Diagnostics;
using System.Text;

namespace AgoyRecorder.Core.FFmpeg;

/// <summary>The one FFmpeg this program is recording with. Other FFmpeg processes are never touched.</summary>
sealed class FFmpegProcess : IDisposable
{
    const int TailLines = 15;

    readonly Process _process;
    readonly StreamWriter? _outputLog;
    readonly Action<string> _log;
    readonly Action _exited;
    readonly Queue<string> _tail = new();
    readonly ManualResetEventSlim _writing = new();     // the output file has been opened
    readonly ManualResetEventSlim _ended = new();
    readonly Thread _reader;

    public bool HasExited => _ended.IsSet || _process.HasExited;
    public int? ExitCode => _process.HasExited ? _process.ExitCode : null;

    /// <param name="exited">Called, on a background thread, when FFmpeg has ended for any reason.</param>
    public FFmpegProcess(string path, IEnumerable<string> arguments, string? outputLogPath, Action<string> log, Action exited)
    {
        _log = log;
        _exited = exited;
        _outputLog = OpenLog(outputLogPath, log);

        var info = new ProcessStartInfo(path)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        log("ffmpeg " + string.Join(" ", info.ArgumentList));

        _process = Process.Start(info) ?? throw new InvalidOperationException("FFmpeg did not start");
        if (!ProcessJob.Add(_process)) log("warning: FFmpeg could not be tied to this program's lifetime");
        _reader = new Thread(Read) { IsBackground = true, Name = "ffmpeg output" };
        _reader.Start();
    }

    static StreamWriter? OpenLog(string? path, Action<string> log)
    {
        if (path == null) return null;
        try
        {
            if (Path.GetDirectoryName(path) is { Length: > 0 } folder) Directory.CreateDirectory(folder);
            return new StreamWriter(path) { AutoFlush = true };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log("cannot write the FFmpeg log: " + ex.Message);
            return null;
        }
    }

    void Read()
    {
        try
        {
            string? progress = null;
            while (_process.StandardError.ReadLine() is { } line)
            {
                // A progress line arrives twice a second; only the last one is worth keeping.
                if (line.StartsWith("frame=", StringComparison.Ordinal))
                {
                    progress = line;
                    continue;
                }
                if (line.StartsWith("Output #0", StringComparison.Ordinal)) _writing.Set();
                lock (_tail)
                {
                    _tail.Enqueue(line);
                    if (_tail.Count > TailLines) _tail.Dequeue();
                }
                _outputLog?.WriteLine(line);
            }
            if (progress != null) _outputLog?.WriteLine(progress);
            _process.WaitForExit();
        }
        catch (Exception ex)
        {
            _log("reading FFmpeg output: " + ex.Message);
        }
        _ended.Set();
        _exited();
    }

    /// <summary>True once FFmpeg has opened its inputs and the output file and is still running.</summary>
    public bool WaitUntilWriting(TimeSpan timeout)
    {
        WaitHandle.WaitAny([_writing.WaitHandle, _ended.WaitHandle], timeout);
        return _writing.IsSet && !_ended.IsSet;
    }

    public string LastLines()
    {
        lock (_tail) return string.Join(Environment.NewLine, _tail);
    }

    /// <summary>Asks FFmpeg to finish the file, and ends it if it has not done so in time.</summary>
    public void Quit(TimeSpan timeout)
    {
        if (_process.HasExited) return;
        try
        {
            _process.StandardInput.Write('q');
            _process.StandardInput.Flush();
        }
        catch (IOException ex) { _log("could not ask FFmpeg to quit: " + ex.Message); }

        if (!_process.WaitForExit(timeout))
        {
            _log("FFmpeg did not stop in time; ending it");
            _process.Kill();
            _process.WaitForExit(2000);
        }
    }

    public void Dispose()
    {
        if (!_process.HasExited)
        {
            _process.Kill();
            _process.WaitForExit(2000);
        }
        if (Thread.CurrentThread != _reader) _reader.Join(2000);
        _outputLog?.Dispose();
        _process.Dispose();
    }
}
