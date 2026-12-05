namespace AgoyRecorder.Core.Audio;

/// <summary>
/// Places the audio of one device on the recording timeline (48 kHz stereo).
/// Each packet is positioned by its capture timestamp. Stretches with no packets stay silent,
/// and a device clock that runs slightly fast or slow is corrected by gentle resampling,
/// so sound can never drift away from the timeline.
/// </summary>
sealed class TimelineBuffer
{
    public const int Rate = 48000;
    const int CapacityFrames = Rate * 20;
    const double SnapThreshold = Rate * 0.050;      // a jump over 50 ms is a real gap, not drift
    const double CorrectionSeconds = 5;             // how quickly a small error is worked off
    const double TrimSeconds = 20;                  // how quickly a steady clock difference is learned
    const double MaxCorrection = 0.005;             // at most 0.5 % speed change
    const int History = 3;

    readonly object _lock = new();
    readonly float[] _ring = new float[CapacityFrames * 2];
    float[] _work = new float[Rate * 2];
    readonly float[] _history = new float[History * 2];

    long _readPos;          // frames already handed to the mixer
    double _writePos;       // timeline position of the next resampled frame
    double _phase = 1;      // resampler position, in input frames, within history + packet
    double _error;          // smoothed placement error, in frames
    double _correction;
    double _clockDifference;    // learned speed difference between the device clock and the recording clock
    bool _started;

    public long Snaps { get; private set; }
    public long LateFrames { get; private set; }
    public double CorrectionPpm => _correction * 1_000_000;
    public double ErrorMs => _error / Rate * 1000;

    /// <summary>The device was reopened: the next packet is placed afresh.</summary>
    public void Restart()
    {
        lock (_lock)
        {
            _started = false;
            _clockDifference = 0;       // possibly a different device now
        }
    }

    /// <param name="stereo">Interleaved stereo samples at the device rate.</param>
    /// <param name="inputRate">Sample rate of <paramref name="stereo"/>.</param>
    /// <param name="timelineFrame">Where the first frame belongs, from its capture timestamp.</param>
    public void Write(ReadOnlySpan<float> stereo, int inputRate, double timelineFrame)
    {
        int frames = stereo.Length / 2;
        if (frames == 0) return;

        lock (_lock)
        {
            double nominalStep = inputRate / (double)Rate;
            double step = nominalStep * (1 - _correction);
            double expected = _writePos + (History - _phase) / step;
            double difference = timelineFrame - expected;

            if (!_started || Math.Abs(difference) > SnapThreshold)
            {
                if (_started) Snaps++;
                _started = true;
                Array.Clear(_history);
                _phase = 1;
                _error = 0;
                _correction = _clockDifference;      // the same device clock still applies
                step = nominalStep * (1 - _correction);
                _writePos = timelineFrame - (History - _phase) / step;
            }
            else
            {
                _error += (difference - _error) * 0.02;
                double errorSeconds = _error / Rate;
                double packetSeconds = frames / (double)inputRate;
                _clockDifference = Math.Clamp(_clockDifference + errorSeconds * packetSeconds / (CorrectionSeconds * TrimSeconds),
                    -MaxCorrection, MaxCorrection);
                _correction = Math.Clamp(errorSeconds / CorrectionSeconds + _clockDifference, -MaxCorrection, MaxCorrection);
                step = nominalStep * (1 - _correction);
            }

            int total = History + frames;
            if (_work.Length < total * 2) _work = new float[total * 2];
            _history.CopyTo(_work, 0);
            stereo.CopyTo(_work.AsSpan(History * 2));

            while (_phase + 2 < total)
            {
                int i = (int)_phase;
                float t = (float)(_phase - i);
                long position = (long)Math.Round(_writePos);
                if (position < _readPos)
                {
                    if (position >= 0) LateFrames++;    // sound from before the start is simply not wanted
                }
                else if (position < _readPos + CapacityFrames)
                {
                    int slot = (int)(position % CapacityFrames) * 2;
                    _ring[slot] = Cubic(_work, i, 0, t);
                    _ring[slot + 1] = Cubic(_work, i, 1, t);
                }
                _writePos += 1;
                _phase += step;
            }

            Array.Copy(_work, (total - History) * 2, _history, 0, History * 2);
            _phase -= total - History;
        }
    }

    /// <summary>Adds the next frames of the timeline into <paramref name="mix"/>. Returns the peak level.</summary>
    public float ReadInto(Span<float> mix)
    {
        float peak = 0;
        lock (_lock)
        {
            for (int f = 0; f < mix.Length / 2; f++, _readPos++)
            {
                int slot = (int)(_readPos % CapacityFrames) * 2;
                for (int c = 0; c < 2; c++)
                {
                    float v = _ring[slot + c];
                    _ring[slot + c] = 0;
                    mix[f * 2 + c] += v;
                    peak = Math.Max(peak, Math.Abs(v));
                }
            }
        }
        return peak;
    }

    static float Cubic(float[] s, int i, int channel, float t)
    {
        float p0 = s[(i - 1) * 2 + channel], p1 = s[i * 2 + channel];
        float p2 = s[(i + 1) * 2 + channel], p3 = s[(i + 2) * 2 + channel];
        return p1 + 0.5f * t * (p2 - p0 + t * (2 * p0 - 5 * p1 + 4 * p2 - p3 + t * (3 * (p1 - p2) + p3 - p0)));
    }
}
