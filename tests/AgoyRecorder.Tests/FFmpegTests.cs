using System.Globalization;
using AgoyRecorder.Core.FFmpeg;
using AgoyRecorder.Core.Recording;
using AgoyRecorder.Core.Video;

namespace AgoyRecorder.Tests;

public class FFmpegArgumentsTests
{
    const string Pipe = @"\\.\pipe\test";

    static RecordingRequest Screen(string output = @"D:\My Recordings\team meeting.mkv") => new()
    {
        FFmpegPath = "ffmpeg.exe",
        OutputPath = output,
        Video = new MonitorVideo(new MonitorInfo("DISPLAY2", 0, 0, 1920, 1080, true, 1234))
    };

    static IReadOnlyList<string> Build(RecordingRequest request) => FFmpegArguments.Build(request, Pipe, 2_000_000);

    static string After(IReadOnlyList<string> arguments, string option) => arguments[arguments.ToList().IndexOf(option) + 1];

    [Fact]
    public void APathWithSpacesStaysOneArgument()
    {
        Assert.Equal(@"D:\My Recordings\team meeting.mkv", Build(Screen())[^1]);
    }

    [Fact]
    public void ExistingFilesAreNotOverwritten()
    {
        var arguments = Build(Screen());

        Assert.Contains("-n", arguments);
        Assert.DoesNotContain("-y", arguments);
    }

    [Theory]
    [InlineData("-shortest")]           // holds back up to 10 s of video
    [InlineData("-stats_period")]       // delays the quit request by up to one period
    public void OptionsThatBreakStoppingAreNotUsed(string option)
    {
        Assert.DoesNotContain(option, Build(Screen()));
    }

    [Fact]
    public void TheFileIsWrittenAsTheRecordingGoes()
    {
        Assert.Equal("1", After(Build(Screen()), "-flush_packets"));
    }

    [Fact]
    public void AMonitorIsCapturedWithoutDriversAndStartsWithTheSound()
    {
        string filter = After(Build(Screen() with { Fps = 12 }), "-filter_complex");

        Assert.Contains("gfxcapture=hmonitor=1234:max_framerate=36:dup_frames=1", filter);
        Assert.Contains("RTCTIME-2000000", filter);
        Assert.Contains("lt(N,108),min(ld(0),ld(1))", filter);      // aligned over the first 3 seconds
        Assert.Contains("fps=12:start_time=0,hwdownload", filter);  // thinned out before copying it over
    }

    [Theory]
    [InlineData(5, 30)]
    [InlineData(10, 30)]
    [InlineData(30, 60)]
    [InlineData(60, 60)]
    public void TheScreenIsCapturedFasterThanTheFileNeedsSoThatChangesAreNotHeldBack(int fps, int capture)
    {
        Assert.Contains($"max_framerate={capture}:", After(Build(Screen() with { Fps = fps }), "-filter_complex"));
    }

    [Fact]
    public void AWebcamPictureIsMovedEarlierByItsDelayWhateverTheLanguageSettings()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");          // writes decimals with a comma
        try
        {
            var arguments = Build(Screen() with { Video = new WebcamVideo("HD Camera (rear)"), WebcamDelayMs = 150 });

            Assert.Contains("video=HD Camera (rear)", arguments);
            Assert.Contains("-copyts", arguments);
            Assert.Contains("[1:v]setpts='(PTS*TB-2.150000)/TB'", After(arguments, "-filter_complex"));
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [Fact]
    public void EncoderQualityAndAudioBitrateFollowTheRequest()
    {
        var graphics = Build(Screen() with { Quality = 21, AudioBitrateKbps = 192 });
        var processor = Build(Screen() with { Encoder = VideoEncoders.Named("libx264"), Quality = 23 });

        Assert.Equal("h264_qsv", After(graphics, "-c:v"));
        Assert.Equal("21", After(graphics, "-global_quality"));
        Assert.Equal("192k", After(graphics, "-b:a"));
        Assert.Equal("libx264", After(processor, "-c:v"));
        Assert.Equal("23", After(processor, "-crf"));
        Assert.Contains("rc-lookahead=0", After(processor, "-x264-params"));
    }
}

public class EncoderArgumentsTests
{
    public static TheoryData<string> Names => new(VideoEncoders.All.Select(e => e.Name));

    [Theory]
    [MemberData(nameof(Names))]
    public void EveryEncoderIsNamedAndGivenAQualityInEachSpeed(string name)
    {
        var encoder = VideoEncoders.Named(name);
        foreach (var speed in Enum.GetValues<EncodingSpeed>())
        {
            var arguments = encoder.Arguments(encoder.UsualQuality, speed).ToList();
            Assert.Equal(["-c:v", name], arguments.Take(2));
            Assert.Contains(encoder.UsualQuality.ToString(), arguments);
        }
    }

    [Theory]
    [InlineData("libx264", "-x264-params", "rc-lookahead=0")]
    [InlineData("libx265", "-x265-params", "rc-lookahead=4")]
    [InlineData("libsvtav1", "-svtav1-params", "lookahead=0")]
    public void EncodersOnTheProcessorHardlyLookAhead(string name, string option, string expected)
    {
        var arguments = VideoEncoders.Named(name).Arguments(30, EncodingSpeed.Normal).ToList();

        Assert.Contains(expected, arguments[arguments.IndexOf(option) + 1]);
    }

    [Fact]
    public void AQualityOutsideTheScaleIsBroughtIn()
    {
        var arguments = VideoEncoders.Named("h264_qsv").Arguments(200, EncodingSpeed.Normal).ToList();

        Assert.Equal("51", arguments[arguments.IndexOf("-global_quality") + 1]);
    }

    [Fact]
    public void ATallPictureIsReducedOnlyWhenAsked()
    {
        var plain = new RecordingRequest
        {
            FFmpegPath = "ffmpeg.exe",
            OutputPath = "a.mkv",
            Video = new WebcamVideo("Camera")
        };

        string Filter(RecordingRequest request) =>
            string.Join(" ", FFmpegArguments.Build(request, "pipe", 0));

        Assert.DoesNotContain("scale=", Filter(plain));
        Assert.Contains("scale=w=-2:h='min(ih,1080)'", Filter(plain with { MaxHeight = 1080 }));
    }
}

public class WebcamListTests
{
    [Fact]
    public void OnlyCamerasAreListedAndNamesInOtherLanguagesSurvive()
    {
        string[] output =
        [
            """[dshow @ 000001] "Microsoft LifeCam VX-5000" (video)""",
            """[dshow @ 000001]   Alternative name "@device_pnp_\\?\usb#vid_045e" """,
            """[in#0 @ 000002] "HP 5MP Camera" (video)""",
            """[dshow @ 000001] "screen-capture-recorder" (video)""",
            """[dshow @ 000001] "Microphone (Microsoft LifeCam VX-5000)" (audio)""",
            """[in#0 @ 000002] "מצלמה" (audio, video)""",
            """[dshow @ 000001] "Something" (none)""",
            "Error opening input: Immediate exit requested"
        ];

        Assert.Equal(["Microsoft LifeCam VX-5000", "HP 5MP Camera", "מצלמה"], Webcams.ParseDeviceList(output));
    }
}

public class FFmpegLocatorTests
{
    static readonly Func<string, string?> Usable = _ => null;

    [Fact]
    public void AChosenLocationThatIsMissingIsReportedAndNotReplaced()
    {
        using var folder = new TempFolder();
        folder.Create(@"ffmpeg\ffmpeg.exe");

        var status = FFmpegLocator.Check(folder.File("gone.exe"), folder.Path, null, null, Usable);

        Assert.False(status.Ok);
        Assert.Contains("gone.exe", status.Problem);
    }

    [Fact]
    public void TheCopyInTheApplicationFolderComesBeforeThePath()
    {
        using var application = new TempFolder();
        using var elsewhere = new TempFolder();
        string own = application.Create(@"ffmpeg\ffmpeg.exe");
        elsewhere.Create("ffmpeg.exe");

        var status = FFmpegLocator.Check(null, application.Path, null, elsewhere.Path, Usable);

        Assert.Equal(own, status.Path);
    }

    [Fact]
    public void AnFFmpegThatCannotRecordTheScreenIsPassedOverForOneThatCan()
    {
        using var application = new TempFolder();
        using var elsewhere = new TempFolder();
        string old = application.Create("ffmpeg.exe");
        string recent = elsewhere.Create("ffmpeg.exe");

        var status = FFmpegLocator.Check(null, application.Path, null, elsewhere.Path,
            path => path == old ? "too old" : null);

        Assert.True(status.Ok);
        Assert.Equal(recent, status.Path);
    }

    [Fact]
    public void WhenOnlyAnOldOneExistsItsProblemIsReported()
    {
        using var application = new TempFolder();
        application.Create("ffmpeg.exe");

        var status = FFmpegLocator.Check(null, application.Path, null, null, _ => "too old");

        Assert.Equal("too old", status.Problem);
    }

    [Fact]
    public void WhenThereIsNoneTheMessageSaysWhereToPutIt()
    {
        using var application = new TempFolder();

        var status = FFmpegLocator.Check(null, application.Path, null, "", Usable);

        Assert.Null(status.Path);
        Assert.Contains(application.File("ffmpeg"), status.Problem);
    }
}
