using AgoyRecorder.Core.Audio;
using AgoyRecorder.Core.Recording;
using AgoyRecorder.Core.Settings;

namespace AgoyRecorder.Tests;

public sealed class RecordingPlannerTests : IDisposable
{
    readonly TempFolder _folder = new();
    readonly FakeInventory _system = new();
    readonly AppSettings _settings;

    public RecordingPlannerTests() => _settings = new AppSettings { RecordingsFolder = _folder.File("recordings") };

    public void Dispose() => _folder.Dispose();

    PlanResult Plan(string? name = null) => RecordingPlanner.Plan(_settings, _system, name, new DateTime(2026, 12, 5, 9, 0, 0));

    [Fact]
    public void ByDefaultTheLeftmostMonitorIsRecordedWithBothSoundSources()
    {
        var plan = Plan();

        Assert.Null(plan.Error);
        Assert.Empty(plan.Warnings);
        Assert.Equal("DISPLAY2", Assert.IsType<MonitorVideo>(plan.Request!.Video).Monitor.Name);
        Assert.Equal([AudioKind.Computer, AudioKind.Microphone], plan.Request.Audio.Select(a => a.Kind));
        Assert.EndsWith("Rec_2026-12-05_09-00-00.mkv", plan.Request.OutputPath);
        Assert.True(Directory.Exists(_settings.RecordingsFolder));
    }

    [Theory]
    [InlineData(true, false, new[] { AudioKind.Computer })]
    [InlineData(false, true, new[] { AudioKind.Microphone })]
    public void ComputerSoundOrMicrophoneCanBeRecordedAlone(bool computer, bool microphone, AudioKind[] expected)
    {
        _settings.RecordComputerAudio = computer;
        _settings.RecordMicrophone = microphone;

        Assert.Equal(expected, Plan().Request!.Audio.Select(a => a.Kind));
    }

    [Fact]
    public void AProblemWithFFmpegStopsEverythingAndIsExplained()
    {
        _system.FFmpeg = new(null, "FFmpeg was not found.");

        var plan = Plan();

        Assert.Null(plan.Request);
        Assert.Equal("FFmpeg was not found.", plan.Error);
    }

    [Fact]
    public void AMissingMonitorIsReplacedWithAWarning()
    {
        _settings.VideoName = "DISPLAY9";

        var plan = Plan();

        Assert.Equal("DISPLAY2", Assert.IsType<MonitorVideo>(plan.Request!.Video).Monitor.Name);
        Assert.Contains("DISPLAY9", Assert.Single(plan.Warnings));
    }

    [Fact]
    public void AMissingWebcamIsAnErrorBecauseTheScreenIsNoSubstitute()
    {
        _settings.VideoKind = VideoSourceKind.Webcam;
        _settings.VideoName = "Unplugged camera";

        var plan = Plan();

        Assert.Null(plan.Request);
        Assert.Contains("Unplugged camera", plan.Error);
    }

    [Fact]
    public void AMissingSavedMicrophoneIsReportedAndStillRecordedFromTheDefault()
    {
        var headset = new DeviceChoice("gone", "USB headset");
        _settings.Microphone = headset;

        var plan = Plan();

        Assert.Contains("USB headset", Assert.Single(plan.Warnings));
        Assert.Equal(headset, plan.Request!.Audio[1].Device);          // it returns to it when plugged back in
    }

    [Fact]
    public void AChosenNameNeverOverwritesAFile()
    {
        _folder.Create(@"recordings\talk.mkv");

        Assert.EndsWith("talk_2.mkv", Plan("talk.mkv").Request!.OutputPath);
    }

    [Fact]
    public void AGraphicsChipIsUsedWhenOneCanAndNothingNeedsSaying()
    {
        var plan = Plan();

        Assert.Equal("h264_qsv", plan.Request!.Encoder.Name);
        Assert.Equal(25, plan.Request.Quality);
        Assert.Empty(plan.Warnings);
        Assert.Equal(TimeSpan.FromMinutes(30), plan.Request.StopAfterQuiet);
    }

    [Theory]
    [InlineData(VideoCodec.H264, "libx264", false)]         // light enough not to mention
    [InlineData(VideoCodec.Av1, "libsvtav1", true)]
    public void WithoutAGraphicsChipTheProcessorEncodes(VideoCodec codec, string expected, bool warned)
    {
        _settings.Codec = codec;
        _system.Encodes = e => !e.IsGraphics;

        var plan = Plan();

        Assert.Equal(expected, plan.Request!.Encoder.Name);
        Assert.Equal(warned, plan.Warnings.Count == 1);
    }

    [Fact]
    public void AskingForAGraphicsChipThatIsNotThereIsAnswered()
    {
        _settings.Encoder = EncoderPreference.Graphics;
        _system.Encodes = e => !e.IsGraphics;

        Assert.Contains("H.264", Assert.Single(Plan().Warnings));
    }

    [Fact]
    public void ACodecNothingCanEncodeIsAnError()
    {
        _settings.Codec = VideoCodec.H265;
        _system.Encodes = e => e.Codec == VideoCodec.H264;

        var plan = Plan();

        Assert.Null(plan.Request);
        Assert.Contains("H.265", plan.Error);
    }

    [Fact]
    public void TheQualityFollowsThePresetOnEachScale()
    {
        _settings.Codec = VideoCodec.Av1;
        _settings.Encoder = EncoderPreference.Processor;
        QualityPresets.Apply(_settings, QualityPreset.HighQuality);

        var request = Plan().Request!;

        Assert.Equal(30, request.Fps);
        Assert.Equal(38, request.Quality);                  // 43 usually, sharper by 5 on a scale to 63
    }

    [Fact]
    public void AQualityChosenByHandIsUsedOnlyOnTheScaleItWasChosenOn()
    {
        _settings.Quality = 19;
        Assert.Equal(19, Plan().Request!.Quality);

        _settings.Codec = VideoCodec.Av1;
        _settings.Encoder = EncoderPreference.Processor;

        Assert.Equal(43, Plan().Request!.Quality);
    }

    [Fact]
    public void StoppingForQuietCanBeSwitchedOff()
    {
        _settings.StopAfterQuietMinutes = 0;

        Assert.Null(Plan().Request!.StopAfterQuiet);
    }

    [Fact]
    public void AFolderThatCannotBeCreatedIsExplained()
    {
        _settings.RecordingsFolder = _folder.Create("a-file") + @"\below";

        var plan = Plan();

        Assert.Null(plan.Request);
        Assert.Contains("recordings folder", plan.Error);
    }
}
