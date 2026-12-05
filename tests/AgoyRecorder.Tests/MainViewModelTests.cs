using AgoyRecorder.App.Services;
using AgoyRecorder.App.ViewModels;
using AgoyRecorder.Core.Recording;
using AgoyRecorder.Core.Settings;

namespace AgoyRecorder.Tests;

public sealed class MainViewModelTests : IDisposable
{
    readonly TempFolder _folder = new();
    readonly FakeTime _time = new();
    readonly FakeInventory _system = new();
    readonly List<FakeSession> _sessions = [];
    readonly List<Problem> _problems = [];
    readonly SettingsService _settings;
    readonly Recorder _recorder;
    string? _startError;

    public MainViewModelTests()
    {
        _settings = new SettingsService(new SettingsStore(_folder.Path));
        _settings.Update(s => s.RecordingsFolder = _folder.File("recordings"));
        _recorder = new Recorder(name => RecordingPlanner.Plan(_settings.Current, _system, name ?? "automatic.mkv", DateTime.Now),
            request =>
            {
                var session = new FakeSession(request) { StartError = _startError };
                _sessions.Add(session);
                return session;
            }, _time, _ => { });
    }

    public void Dispose()
    {
        _recorder.Dispose();
        _folder.Dispose();
    }

    MainViewModel Model()
    {
        var model = new MainViewModel(_recorder, _settings, _system, action => action(), _ => { });
        model.ProblemFound += _problems.Add;
        return model;
    }

    async Task<MainViewModel> Looked()
    {
        var model = Model();
        await model.LookAgainAsync();
        return model;
    }

    AppSettings Saved => new SettingsStore(_folder.Path).Load().Settings;

    [Fact]
    public async Task AtFirstTheLeftmostMonitorAndBothSoundSourcesAreChosen()
    {
        var model = await Looked();

        Assert.Equal(["Monitor 1 · 1920×1080 · main", "Monitor 2 · 1920×1080", "Webcam · LifeCam"],
            model.VideoChoices.Select(c => c.Label));
        Assert.Equal(model.VideoChoices[0], model.SelectedVideo);
        Assert.Equal("Computer + Mic", model.SelectedAudio!.Label);
        Assert.Equal("Ready", model.StatusText);
        Assert.Equal("<automatic>", model.FileNameText);
        Assert.Equal("Never", model.SelectedStopAfter!.Label);
    }

    [Fact]
    public async Task AChosenWebcamIsSaved()
    {
        var model = await Looked();

        model.SelectedVideo = model.VideoChoices[2];

        Assert.Equal(VideoSourceKind.Webcam, Saved.VideoKind);
        Assert.Equal("LifeCam", Saved.VideoName);
    }

    [Fact]
    public async Task ChoosingTheLeftmostMonitorMeansWhicheverIsLeftmostLater()
    {
        var model = await Looked();
        model.SelectedVideo = model.VideoChoices[1];
        Assert.Equal("DISPLAY1", Saved.VideoName);

        model.SelectedVideo = model.VideoChoices[0];

        Assert.Null(Saved.VideoName);
    }

    [Fact]
    public async Task ASavedMonitorThatIsGoneIsShownAsSuch()
    {
        _settings.Update(s => s.VideoName = "DISPLAY9");

        var model = await Looked();

        Assert.Equal("DISPLAY9 (not connected)", model.SelectedVideo!.Label);
        Assert.Equal("DISPLAY9", Saved.VideoName);          // it comes back when the monitor does
    }

    [Fact]
    public async Task ASavedWebcamIsNotCalledMissingBeforeTheCamerasHaveBeenListed()
    {
        _settings.Update(s => { s.VideoKind = VideoSourceKind.Webcam; s.VideoName = "LifeCam"; });
        var model = Model();
        _system.FFmpeg = new(null, "FFmpeg was not found.");       // so the cameras cannot be listed

        await model.LookAgainAsync();

        Assert.Equal("Webcam · LifeCam", model.SelectedVideo!.Label);
    }

    [Fact]
    public void ChoosingTheMicrophoneAloneIsSaved()
    {
        var model = Model();

        model.SelectedAudio = model.AudioChoices.Single(c => c.Label == "Mic only");

        Assert.False(Saved.RecordComputerAudio);
        Assert.True(Saved.RecordMicrophone);
        Assert.Single(model.ListeningInputs);
    }

    [Fact]
    public async Task TheWindowFollowsARecordingFromStartToFile()
    {
        var model = Model();

        await model.ToggleAsync();
        Assert.Equal("Recording", model.StatusText);
        Assert.Equal("Stop recording", model.ButtonText);
        Assert.Equal("automatic.mkv", model.FileNameText);
        _time.Advance(TimeSpan.FromSeconds(3724));
        model.Tick(default);
        Assert.Equal("01:02:05", model.ElapsedText);       // the fake had a second recorded already

        await model.ToggleAsync();

        Assert.Equal("Ready", model.StatusText);
        Assert.Equal("Start recording", model.ButtonText);
        Assert.Equal("00:00:00", model.ElapsedText);
        Assert.Equal("Saved automatic.mkv", model.Notice!.Text);
        Assert.False(model.Notice.IsWarning);
        Assert.EndsWith("automatic.mkv", model.Notice.File);
        Assert.Empty(_problems);
    }

    [Fact]
    public async Task ARecordingThatCannotStartIsExplainedWithWhatFFmpegSaid()
    {
        _startError = "FFmpeg could not start recording.\r\nline one\r\nline two";
        var model = Model();

        await model.StartAsync();

        var problem = Assert.Single(_problems);
        Assert.Equal("The recording could not start", problem.Title);
        Assert.Equal("FFmpeg could not start recording.", problem.Message);
        Assert.Equal("line one\r\nline two", problem.Details);
        Assert.True(model.IsIdle);
    }

    [Fact]
    public async Task ARecordingThatFailsInterruptsTheUser()
    {
        var model = Model();
        var told = new TaskCompletionSource<Problem>(TaskCreationOptions.RunContinuationsAsynchronously);
        model.ProblemFound += told.SetResult;
        await model.StartAsync();

        _sessions[0].Fail("FFmpeg stopped unexpectedly.");
        var problem = await told.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal("The recording stopped unexpectedly", problem.Title);
        Assert.Contains("automatic.mkv", problem.Message);
        Assert.True(model.Notice!.IsWarning);
    }

    [Fact]
    public async Task WarningsFromTheRecordingStayInViewAfterItIsSaved()
    {
        var model = Model();
        var notified = new List<string>();
        model.Notification += (_, text) => notified.Add(text);
        await model.StartAsync();

        _sessions[0].Warn("Now recording microphone from 'Array'.");
        await model.StopAsync();

        Assert.Equal("Now recording microphone from 'Array'.\nSaved automatic.mkv", model.Notice!.Text);
        Assert.True(model.Notice.IsWarning);
        Assert.Contains("Now recording microphone from 'Array'.", notified);
    }

    [Fact]
    public async Task WhyARecordingWasStoppedForTheUserIsSaid()
    {
        var model = Model();
        await model.StartAsync();

        _recorder.StopForSleep();

        Assert.StartsWith(Recorder.SleepNote, model.Notice!.Text);
    }

    [Fact]
    public async Task StopAfterCountsDown()
    {
        var model = Model();
        await model.StartAsync();

        model.SelectedStopAfter = model.StopAfterChoices.Single(c => c.Label == "1 minute");
        _time.Advance(TimeSpan.FromSeconds(20));
        model.Tick(default);

        Assert.Equal("Stops in 00:00:40", model.StopsInText);
        await model.StopAsync();
        Assert.Null(model.StopsInText);
        Assert.Equal("Never", model.SelectedStopAfter!.Label);
    }

    [Fact]
    public async Task AQuietRecordingIsAnnouncedAndCanBeKept()
    {
        var model = Model();
        var notified = new List<string>();
        model.Notification += (title, _) => notified.Add(title);
        await model.StartAsync();

        _sessions[0].QuietFor = TimeSpan.FromSeconds(29 * 60 + 10);
        _recorder.CheckLimits();

        Assert.True(model.HasQuietWarning);
        Assert.EndsWith("stops in 00:00:50.", model.QuietText);
        Assert.Equal(["Nothing to hear"], notified);

        model.KeepRecording();

        Assert.False(model.HasQuietWarning);
        Assert.True(model.IsRecording);
    }

    [Fact]
    public async Task ShortcutsStartAndStop()
    {
        var model = Model();
        Assert.Equal("Start recording (Ctrl+Alt+R from any program)", model.ToggleHint);

        await model.DoAsync(ShortcutAction.Stop);
        Assert.Empty(_sessions);

        await model.DoAsync(ShortcutAction.Start);
        await model.DoAsync(ShortcutAction.Start);
        Assert.Single(_sessions);
        Assert.True(model.IsRecording);

        await model.DoAsync(ShortcutAction.Toggle);
        Assert.True(model.IsIdle);
    }

    [Fact]
    public async Task RenamingShowsTheNewName()
    {
        var model = Model();
        Assert.Equal("", model.NameToEdit);
        Assert.True(model.Rename("planning", out _));
        Assert.Equal("planning.mkv", model.FileNameText);

        await model.StartAsync();
        Assert.Equal("planning", model.NameToEdit);
        model.Rename("review", out _);

        Assert.Equal("review.mkv", model.FileNameText);
        Assert.Contains("planning.mkv", model.FileNameHint);
    }

    [Fact]
    public async Task MissingFFmpegIsSaidWithoutBeingAsked()
    {
        _system.FFmpeg = new(null, "FFmpeg was not found.");

        var model = await Looked();

        Assert.Equal("FFmpeg was not found.", model.FFmpegProblem);
        Assert.Equal("Not ready", model.StatusText);
    }

    [Fact]
    public void SettingsThatCouldNotBeReadAreReportedInTheWindow()
    {
        _folder.Create("broken\\" + SettingsStore.FileName, "{");
        var settings = new SettingsService(new SettingsStore(_folder.File("broken")));

        var model = new MainViewModel(_recorder, settings, _system, action => action(), _ => { });

        Assert.Contains("could not be read", model.Notice!.Text);
    }

    [Theory]
    [InlineData(0f, 0, 0)]
    [InlineData(1f, 0, 1)]
    [InlineData(0.001f, 0, 0)]              // 60 dB down
    [InlineData(0.0316f, 0, 0.5)]           // 30 dB down
    [InlineData(0f, 0.8, 0.73)]             // falls gently
    public void TheMetersUseADecibelScale(float peak, double previous, double expected)
    {
        Assert.Equal(expected, MainViewModel.Meter(peak, previous), 2);
    }
}

public sealed class SettingsViewModelTests : IDisposable
{
    readonly TempFolder _folder = new();
    readonly FakeInventory _system = new();
    readonly SettingsService _settings;

    public SettingsViewModelTests()
    {
        _settings = new SettingsService(new SettingsStore(_folder.Path));
        _settings.Update(s => s.RecordingsFolder = _folder.File("recordings"));
    }

    public void Dispose() => _folder.Dispose();

    [Fact]
    public async Task ChoosingAPresetSetsItsValuesAndChangingOneIsNoticed()
    {
        var window = new SettingsViewModel(_settings, _system);
        await window.LookAsync();

        window.HighQualityChosen = true;
        Assert.Equal(30, window.Fps);
        Assert.Equal(192, window.AudioBitrateKbps);
        Assert.Equal(21, window.Quality);
        Assert.False(window.PresetAdjusted);

        window.Fps = 15;
        Assert.True(window.PresetAdjusted);

        window.BackToPreset();
        Assert.Equal(30, window.Fps);
        Assert.Null(window.Save());
        Assert.Equal(QualityPreset.HighQuality, _settings.Current.Preset);
        Assert.Null(_settings.Current.Quality);
    }

    [Fact]
    public async Task TheQualityScaleFollowsTheEncoder()
    {
        var window = new SettingsViewModel(_settings, _system);
        await window.LookAsync();
        window.Quality = 19;
        Assert.True(window.PresetAdjusted);

        window.Codec = VideoCodec.Av1;
        window.Preference = EncoderPreference.Processor;
        await window.ChooseEncoderAsync();

        Assert.Equal(63, window.QualityMaximum);
        Assert.Equal(43, window.Quality);
        Assert.StartsWith("Will use AV1 on the processor.", window.WillUse);
        Assert.False(window.PresetAdjusted);
    }

    [Fact]
    public async Task ACodecThatCannotBeEncodedHereIsSaidSo()
    {
        _system.Encodes = e => e.Codec != VideoCodec.Av1;
        var window = new SettingsViewModel(_settings, _system) { Codec = VideoCodec.Av1 };

        await window.ChooseEncoderAsync();

        Assert.True(window.WillUseProblem);
        Assert.False(window.CanSetQuality);
    }

    [Fact]
    public void ShortcutsAreSavedAndANonsenseOneRefused()
    {
        var window = new SettingsViewModel(_settings, _system) { StartShortcut = "F9", StopShortcut = "" };
        Assert.Equal("None", window.StopShortcutText);
        Assert.Null(window.Save());
        Assert.Equal("F9", _settings.Current.StartShortcut);
        Assert.Equal("", _settings.Current.StopShortcut);

        window.StartShortcut = "R";
        Assert.NotNull(window.Save());
    }

    [Fact]
    public void NothingChangesUntilSaved()
    {
        var window = new SettingsViewModel(_settings, _system) { Fps = 30 };

        Assert.Equal(10, _settings.Current.Fps);
        Assert.Null(window.Save());
        Assert.Equal(30, _settings.Current.Fps);
    }

    [Fact]
    public void SavingKeepsChoicesMadeInTheMainWindowMeanwhile()
    {
        var window = new SettingsViewModel(_settings, _system);
        _settings.Update(s => s.RecordMicrophone = false);

        window.Save();

        Assert.False(_settings.Current.RecordMicrophone);
    }

    [Fact]
    public void ARecordingsFolderHasToBeUsable()
    {
        var window = new SettingsViewModel(_settings, _system) { RecordingsFolder = "relative" };
        Assert.NotNull(window.Save());

        window.RecordingsFolder = _folder.Create("a-file") + @"\below";
        Assert.NotNull(window.Save());

        window.RecordingsFolder = $"\"{_folder.File("new")}\"";          // as pasted from Explorer
        Assert.Null(window.Save());
        Assert.Equal(_folder.File("new"), _settings.Current.RecordingsFolder);
    }

    [Fact]
    public void TheWindowsDefaultDeviceIsNamed()
    {
        var window = new SettingsViewModel(_settings, _system);

        Assert.Equal("Windows default (LifeCam microphone)", window.Microphone!.Label);
    }

    [Fact]
    public void AMissingSavedMicrophoneStaysListedAndChosen()
    {
        var headset = new Core.Audio.DeviceChoice("gone", "USB headset");
        _settings.Update(s => s.Microphone = headset);

        var window = new SettingsViewModel(_settings, _system);
        window.Save();

        Assert.Equal("USB headset (not connected)", window.Microphone!.Label);
        Assert.Equal(headset, _settings.Current.Microphone);
    }

    [Fact]
    public void ASavedDeviceWhoseIdChangedIsRecognisedByName()
    {
        var saved = new Core.Audio.DeviceChoice("old-id", "LifeCam microphone");
        _settings.Update(s => s.Microphone = saved);

        var window = new SettingsViewModel(_settings, _system);

        Assert.Equal("LifeCam microphone", window.Microphone!.Label);
        Assert.Equal(2, window.Microphones.Count);
    }

    [Fact]
    public void AFrameRateSetByHandStaysOffered()
    {
        _settings.Update(s => s.Fps = 12);

        Assert.Contains(new SettingsViewModel(_settings, _system).FrameRates, c => c.Value == 12);
    }
}
