namespace AgoyRecorder.Core.Audio;

/// <summary>
/// Notices when nothing has been played or said for a while, so that a forgotten recording can be
/// ended. A single knock or click does not count as sound: it takes two seconds with something in
/// them out of any ten.
/// </summary>
sealed class SilenceDetector
{
    const int WindowFrames = TimelineBuffer.Rate;           // loudness is judged a second at a time
    const int Span = 10;                                    // seconds looked at together
    const int Needed = 2;                                   // how many of those must have sound

    // Root mean square, relative to full scale. Computer sound is exactly zero when nothing plays.
    // A webcam microphone in a quiet room measured -62 dB (-48 dB in its loudest second), and
    // speech near a microphone is -40 dB or louder.
    static readonly double ComputerThreshold = Power(-60), MicrophoneThreshold = Power(-50);

    readonly double[] _energy = new double[2];              // one for each AudioKind
    readonly bool[] _recent = new bool[Span];
    int _frames;
    long _seconds, _lastSound;
    volatile bool _resetRequested;

    /// <summary>How long it has been quiet, in recording time. Safe to read from any thread.</summary>
    public TimeSpan Quiet => TimeSpan.FromSeconds(Interlocked.Read(ref _seconds) - Interlocked.Read(ref _lastSound));

    /// <summary>The user wants to go on: start counting afresh.</summary>
    public void Reset() => _resetRequested = true;

    /// <param name="stereo">The next stretch of one source, interleaved stereo.</param>
    public void Add(AudioKind kind, ReadOnlySpan<float> stereo)
    {
        double sum = 0;
        foreach (float sample in stereo) sum += (double)sample * sample;
        _energy[(int)kind] += sum;
    }

    /// <summary>Call once every source has added the same stretch.</summary>
    public void Advance(int frames)
    {
        if (_resetRequested)
        {
            _resetRequested = false;
            Interlocked.Exchange(ref _lastSound, Interlocked.Read(ref _seconds));
        }
        _frames += frames;
        if (_frames < WindowFrames) return;

        double samples = _frames * 2.0;
        bool sound = _energy[(int)AudioKind.Computer] / samples > ComputerThreshold ||
                     _energy[(int)AudioKind.Microphone] / samples > MicrophoneThreshold;
        Array.Clear(_energy);
        _frames = 0;

        long second = Interlocked.Read(ref _seconds);
        _recent[second % Span] = sound;
        Interlocked.Increment(ref _seconds);
        if (sound && _recent.Count(heard => heard) >= Needed) Interlocked.Exchange(ref _lastSound, second + 1);
    }

    static double Power(double decibels) => Math.Pow(10, decibels / 10);
}
