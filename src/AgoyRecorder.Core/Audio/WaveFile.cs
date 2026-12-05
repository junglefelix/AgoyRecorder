using System.Runtime.InteropServices;
using NAudio.Wave;

namespace AgoyRecorder.Core.Audio;

/// <summary>Optional copy of one source, on the same timeline as the recording, for testing.</summary>
sealed class WaveFile(string path) : IDisposable
{
    readonly WaveFileWriter _writer = new(path, WaveFormat.CreateIeeeFloatWaveFormat(TimelineBuffer.Rate, 2));
    readonly object _lock = new();
    bool _closed;

    public void Write(float[] samples)
    {
        lock (_lock)
            if (!_closed) _writer.Write(MemoryMarshal.AsBytes(samples.AsSpan()));
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_closed) return;
            _closed = true;
            _writer.Dispose();
        }
    }
}
