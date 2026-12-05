using AgoyRecorder.Core.Audio;

namespace AgoyRecorder.Tests;

public class TimelineBufferTests
{
    const int Rate = TimelineBuffer.Rate;
    const int Packet = 480;                 // 10 ms
    const float Level = 0.5f;

    static readonly float[] Sound = Enumerable.Repeat(Level, Packet * 2).ToArray();

    static float[] Read(TimelineBuffer timeline, double seconds)
    {
        var mix = new float[(int)(seconds * Rate) * 2];
        timeline.ReadInto(mix);
        return mix;
    }

    static void AssertLevel(float[] mix, double from, double to, float expected)
    {
        for (int i = (int)(from * Rate) * 2; i < (int)(to * Rate) * 2; i++)
            Assert.True(Math.Abs(mix[i] - expected) < 0.01f, $"at {i / 2.0 / Rate:F4} s the level is {mix[i]}, not {expected}");
    }

    [Fact]
    public void NothingWrittenIsSilence()
    {
        AssertLevel(Read(new TimelineBuffer(), 1), 0, 1, 0);
    }

    [Fact]
    public void SoundLandsWhereItsTimestampSays()
    {
        var timeline = new TimelineBuffer();
        for (int i = 0; i < 100; i++) timeline.Write(Sound, Rate, Rate / 2 + i * Packet);

        var mix = Read(timeline, 2);

        AssertLevel(mix, 0, 0.499, 0);
        AssertLevel(mix, 0.501, 1.499, Level);
        AssertLevel(mix, 1.501, 2, 0);
        Assert.Equal(0, timeline.Snaps);
        Assert.Equal(0, timeline.LateFrames);
    }

    [Theory]
    [InlineData(1625)]          // how fast the LifeCam VX-5000 microphone really runs
    [InlineData(-800)]
    [InlineData(0)]
    public void ADeviceClockThatRunsFastOrSlowIsCorrectedWithoutBreakingTheSound(int partsPerMillion)
    {
        var timeline = new TimelineBuffer();
        double packetSeconds = Packet / (Rate * (1 + partsPerMillion / 1e6));   // a fast device fills packets sooner
        var chunk = new float[Packet * 2];
        long read = 0;
        int broken = 0;

        for (int i = 0; i * packetSeconds < 180; i++)
        {
            timeline.Write(Sound, Rate, i * packetSeconds * Rate);
            while (read + Packet <= (i * packetSeconds - 0.3) * Rate)           // the mixer runs 0.3 s behind
            {
                Array.Clear(chunk);
                timeline.ReadInto(chunk);
                read += Packet;
                if (read > Rate && chunk.Any(v => Math.Abs(v - Level) > 0.01f)) broken++;
            }
        }

        Assert.Equal(0, broken);
        Assert.Equal(0, timeline.Snaps);
        Assert.Equal(0, timeline.LateFrames);
        Assert.InRange(timeline.CorrectionPpm, -partsPerMillion - 30, -partsPerMillion + 30);
        Assert.InRange(timeline.ErrorMs, -1, 1);
    }

    [Fact]
    public void ARealGapStaysSilentAndSoundResumesAtTheRightTime()
    {
        var timeline = new TimelineBuffer();
        for (int i = 0; i < 100; i++) timeline.Write(Sound, Rate, i * Packet);
        for (int i = 0; i < 100; i++) timeline.Write(Sound, Rate, 3 * Rate + i * Packet);

        var mix = Read(timeline, 4);

        AssertLevel(mix, 0.001, 0.999, Level);
        AssertLevel(mix, 1.001, 2.999, 0);
        AssertLevel(mix, 3.001, 3.999, Level);
        Assert.Equal(1, timeline.Snaps);
    }

    [Fact]
    public void SoundForAMomentAlreadyMixedIsCountedAsLate()
    {
        var timeline = new TimelineBuffer();
        Read(timeline, 1);

        timeline.Write(Sound, Rate, Rate / 2);

        Assert.True(timeline.LateFrames > 0);
    }

    [Fact]
    public void SoundFromBeforeTheRecordingStartedIsIgnored()
    {
        var timeline = new TimelineBuffer();

        timeline.Write(Sound, Rate, -3 * Packet);

        Assert.Equal(0, timeline.LateFrames);
        AssertLevel(Read(timeline, 0.1), 0, 0.1, 0);
    }

    [Fact]
    public void ADeviceWithAnotherSampleRateIsConverted()
    {
        var timeline = new TimelineBuffer();
        const int deviceRate = 44100, devicePacket = 441;
        var sound = Enumerable.Repeat(Level, devicePacket * 2).ToArray();
        for (int i = 0; i < 100; i++) timeline.Write(sound, deviceRate, i * Packet);

        var mix = Read(timeline, 1.1);

        AssertLevel(mix, 0.001, 0.999, Level);
        AssertLevel(mix, 1.001, 1.1, 0);
        Assert.Equal(0, timeline.Snaps);
    }
}
