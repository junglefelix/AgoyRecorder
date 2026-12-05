using System.Globalization;

namespace AgoyRecorder.Core;

/// <summary>A log file that cannot grow without limit: when full it is set aside and a new one begun.</summary>
public sealed class RollingLog : IDisposable
{
    readonly string _path;
    readonly long _maxBytes;
    readonly int _olderFiles;
    readonly object _lock = new();
    StreamWriter? _writer;
    bool _closed;

    public RollingLog(string path, long maxBytes = 2_000_000, int olderFiles = 3)
    {
        _path = path;
        _maxBytes = maxBytes;
        _olderFiles = olderFiles;
    }

    /// <summary>Logging never gets in the way of recording: if the file cannot be written, the line is lost.</summary>
    public void Write(string message)
    {
        lock (_lock)
        {
            if (_closed) return;
            try
            {
                _writer ??= Open();
                string time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
                _writer.WriteLine($"{time}  {message}");
                if (_writer.BaseStream.Length >= _maxBytes) Roll();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    StreamWriter Open()
    {
        if (Path.GetDirectoryName(_path) is { Length: > 0 } folder) Directory.CreateDirectory(folder);
        var stream = new FileStream(_path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        return new StreamWriter(stream) { AutoFlush = true };
    }

    void Roll()
    {
        _writer?.Dispose();
        _writer = null;
        for (int n = _olderFiles - 1; n >= 1; n--)
            if (File.Exists($"{_path}.{n}")) File.Move($"{_path}.{n}", $"{_path}.{n + 1}", true);
        if (_olderFiles > 0) File.Move(_path, _path + ".1", true);
        else File.Delete(_path);
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _closed = true;
            _writer?.Dispose();
            _writer = null;
        }
    }
}
