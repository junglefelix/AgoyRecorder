using AgoyRecorder.Core.Audio;

namespace AgoyRecorder.Tests;

public class SilenceDetectorTests
{
    const int Chunk = TimelineBuffer.Rate / 10;          // a tenth of a second, as the mixer hands it over

    readonly SilenceDetector _detector = new();

    static float[] At(double decibels) => Enumerable.Repeat((float)Math.Pow(10, decibels / 20), Chunk * 2).ToArray();

    static readonly float[] Silence = new float[Chunk * 2];

    void Feed(double seconds, float[] computer, float[] microphone)
    {
        for (int i = 0; i < (int)Math.Round(seconds * 10); i++)
        {
            _detector.Add(AudioKind.Computer, computer);
            _detector.Add(AudioKind.Microphone, microphone);
            _detector.Advance(Chunk);
        }
    }

    [Fact]
    public void SilenceAddsUp()
    {
        Feed(90, Silence, Silence);

        Assert.Equal(TimeSpan.FromSeconds(90), _detector.Quiet);
    }

    [Fact]
    public void TheNoiseOfAQuietRoomIsStillSilence()
    {
        Feed(60, Silence, At(-60));

        Assert.Equal(TimeSpan.FromSeconds(60), _detector.Quiet);
    }

    [Theory]
    [InlineData(-45, -120)]         // something faint from the computer
    [InlineData(-120, -40)]         // someone speaking
    public void SoundFromEitherSourceStartsTheCountAgain(double computer, double microphone)
    {
        Feed(60, Silence, Silence);

        Feed(3, At(computer), At(microphone));

        Assert.True(_detector.Quiet < TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void ASingleKnockIsNotSound()
    {
        Feed(60, Silence, Silence);

        Feed(0.5, Silence, At(-20));
        Feed(30, Silence, Silence);

        Assert.True(_detector.Quiet > TimeSpan.FromSeconds(89));
    }

    [Fact]
    public void SpeechNowAndThenKeepsARecordingAlive()
    {
        for (int i = 0; i < 20; i++)
        {
            Feed(2, Silence, At(-35));
            Feed(20, Silence, Silence);
        }

        Assert.True(_detector.Quiet < TimeSpan.FromSeconds(25));
    }

    [Fact]
    public void ResettingStartsAfresh()
    {
        Feed(60, Silence, Silence);

        _detector.Reset();
        Feed(5, Silence, Silence);

        Assert.True(_detector.Quiet <= TimeSpan.FromSeconds(5));
    }
}
