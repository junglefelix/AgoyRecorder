using System.Text;
using AgoyRecorder.Core;
using AgoyRecorder.Core.Audio;
using AgoyRecorder.Core.Recording;
using AgoyRecorder.Core.Settings;

namespace AgoyRecorder.Tests;

public class SettingsTests
{
    [Fact]
    public void WithNothingSavedBothSoundSourcesAndTheLeftmostMonitorAreRecorded()
    {
        using var folder = new TempFolder();

        var (settings, problem) = new SettingsStore(folder.Path).Load();

        Assert.Null(problem);
        Assert.True(settings.RecordComputerAudio);
        Assert.True(settings.RecordMicrophone);
        Assert.Null(settings.VideoName);
        Assert.Equal(10, settings.Fps);
        Assert.Equal(VideoCodec.H264, settings.Codec);
        Assert.Equal(EncoderPreference.Automatic, settings.Encoder);
        Assert.Equal(30, settings.StopAfterQuietMinutes);
        Assert.Equal("Ctrl+Alt+R", settings.StartShortcut);
        Assert.Equal("Ctrl+Alt+S", settings.StopShortcut);
        Assert.True(QualityPresets.IsAsPreset(settings));
    }

    [Fact]
    public void SettingsSurviveSavingAndLoading()
    {
        using var folder = new TempFolder();
        var store = new SettingsStore(folder.Path);

        store.Save(new AppSettings
        {
            RecordingsFolder = @"D:\Talks",
            VideoKind = VideoSourceKind.Webcam,
            VideoName = "LifeCam",
            RecordComputerAudio = false,
            Microphone = new DeviceChoice("id-7", "מיקרופון"),
            Codec = VideoCodec.Av1,
            Encoder = EncoderPreference.Processor,
            Quality = 40,
            QualityScale = 63
        });
        var settings = store.Load().Settings;

        Assert.Equal(@"D:\Talks", settings.RecordingsFolder);
        Assert.Equal(VideoSourceKind.Webcam, settings.VideoKind);
        Assert.False(settings.RecordComputerAudio);
        Assert.Equal(new DeviceChoice("id-7", "מיקרופון"), settings.Microphone);
        Assert.Equal(EncoderPreference.Processor, settings.Encoder);
        Assert.Equal(40, settings.Quality);
        Assert.Contains("\"Av1\"", File.ReadAllText(store.FilePath));       // readable if edited by hand
    }

    [Fact]
    public void AnUnreadableFileIsKeptAsideAndReported()
    {
        using var folder = new TempFolder();
        folder.Create(SettingsStore.FileName, "{ not json");

        var (settings, problem) = new SettingsStore(folder.Path).Load();

        Assert.NotNull(problem);
        Assert.Equal(10, settings.Fps);
        Assert.Equal("{ not json", File.ReadAllText(folder.File(SettingsStore.FileName + ".bad")));
    }

    [Fact]
    public void ValuesEditedOutOfRangeAreBroughtBack()
    {
        using var folder = new TempFolder();
        folder.Create(SettingsStore.FileName, """{ "Fps": 0, "Quality": 99, "AudioBitrateKbps": 5, "RecordingsFolder": "" }""");

        var settings = new SettingsStore(folder.Path).Load().Settings;

        Assert.Equal(1, settings.Fps);
        Assert.Equal(51, settings.Quality);
        Assert.Equal(64, settings.AudioBitrateKbps);
        Assert.NotEmpty(settings.RecordingsFolder);
    }

    [Fact]
    public void TheRecordingsFolderIsTakenFromTheOldApplicationOnce()
    {
        using var folder = new TempFolder();
        // Exactly as the old application wrote it: says UTF-16, is UTF-8.
        File.WriteAllText(folder.File(SettingsStore.OldFileName), """
            <?xml version="1.0" encoding="utf-16"?>
            <AppConfig>
              <FFMpegPath>c:\Apps\ffmpeg.exe</FFMpegPath>
              <RecordingBaseDir>d:\TestRec\</RecordingBaseDir>
            </AppConfig>
            """, new UTF8Encoding(false));
        var store = new SettingsStore(folder.Path);

        var settings = store.Load().Settings;

        Assert.Equal(@"d:\TestRec\", settings.RecordingsFolder);
        Assert.Null(settings.FFmpegPath);               // the old FFmpeg cannot record without drivers
        Assert.True(File.Exists(store.FilePath));
    }
}

public class RollingLogTests
{
    [Fact]
    public void TheLogIsSetAsideWhenFullAndOnlyAFewOldOnesAreKept()
    {
        using var folder = new TempFolder();
        string path = folder.File("app.log");

        using (var log = new RollingLog(path, maxBytes: 200, olderFiles: 2))
            for (int i = 0; i < 50; i++) log.Write($"line {i} {new string('x', 80)}");

        var files = Directory.GetFiles(folder.Path).Select(Path.GetFileName).Order().ToList();
        Assert.Subset(new HashSet<string?> { "app.log", "app.log.1", "app.log.2" }, files.ToHashSet());
        Assert.Contains("app.log.2", files);
        Assert.All(Directory.GetFiles(folder.Path), f => Assert.True(new FileInfo(f).Length < 600));
    }
}
