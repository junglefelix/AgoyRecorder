using AgoyRecorder.Core.Audio;
using AgoyRecorder.Core.Recording;
using AgoyRecorder.Core.Video;

namespace AgoyRecorder.Tests;

public sealed class RecorderTests : IDisposable
{
    readonly TempFolder _folder = new();
    readonly FakeTime _time = new();
    readonly List<FakeSession> _sessions = [];
    readonly List<RecordingResult> _results = [];
    readonly List<string> _warnings = [];
    readonly Recorder _recorder;
    string? _planError, _startError;
    TimeSpan? _quietLimit;
    IReadOnlyList<AudioInput> _audio = [new(AudioKind.Computer, null)];

    public RecorderTests()
    {
        _recorder = new Recorder(Plan, request =>
        {
            var session = new FakeSession(request) { StartError = _startError };
            _sessions.Add(session);
            return session;
        }, _time, _ => { });
        _recorder.Finished += _results.Add;
        _recorder.Warning += _warnings.Add;
    }

    public void Dispose()
    {
        _recorder.Dispose();
        _folder.Dispose();
    }

    PlanResult Plan(string? name) => _planError != null
        ? new(null, [], _planError)
        : new(new RecordingRequest
        {
            FFmpegPath = "ffmpeg.exe",
            OutputPath = RecordingNames.Unique(_folder.Path, name ?? "automatic.mkv"),
            Video = new MonitorVideo(FakeInventory.Monitor("DISPLAY2", 0)),
            Audio = _audio,
            StopAfterQuiet = _quietLimit
        }, [], null);

    async Task Started() => Assert.Null(await _recorder.StartAsync());

    Task<RecordingResult> NextResult()
    {
        var next = new TaskCompletionSource<RecordingResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        _recorder.Finished += result => next.TrySetResult(result);
        return next.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task StartingAndStoppingProducesAFile()
    {
        await Started();
        Assert.Equal(RecorderState.Recording, _recorder.State);
        Assert.Equal(_folder.File("automatic.mkv"), _recorder.CurrentFile);

        var result = await _recorder.StopAsync();

        Assert.Equal(RecorderState.Idle, _recorder.State);
        Assert.True(result!.Saved);
        Assert.Null(result.Error);
        Assert.Equal([result], _results);
        Assert.True(_sessions[0].Disposed);
    }

    [Fact]
    public async Task ElapsedTimeCountsFromWhereTheFileBegins()
    {
        await Started();
        _time.Advance(TimeSpan.FromSeconds(10));

        Assert.Equal(FakeSession.AlreadyRecorded + TimeSpan.FromSeconds(10), _recorder.Elapsed);
    }

    [Fact]
    public async Task ASecondRecordingCannotStartOnTopOfTheFirst()
    {
        await Started();

        Assert.NotNull(await _recorder.StartAsync());
        Assert.Single(_sessions);
    }

    [Fact]
    public async Task StoppingWhenIdleDoesNothing()
    {
        Assert.Null(await _recorder.StopAsync());
        Assert.Empty(_results);
    }

    [Fact]
    public async Task StopAfterEndsTheRecordingOnTime()
    {
        await Started();
        _recorder.SetStopAfter(TimeSpan.FromMinutes(1));

        _time.Advance(TimeSpan.FromSeconds(59));
        _recorder.CheckLimits();
        Assert.Equal(RecorderState.Recording, _recorder.State);
        Assert.Equal(TimeSpan.FromSeconds(1), _recorder.StopsIn);

        var finished = NextResult();
        _time.Advance(TimeSpan.FromSeconds(1));
        _recorder.CheckLimits();

        Assert.True((await finished).Saved);
        Assert.Equal(RecorderState.Idle, _recorder.State);
    }

    [Fact]
    public async Task StopAfterChosenBeforeStartingCountsFromTheBeginningOfTheFile()
    {
        _recorder.SetStopAfter(TimeSpan.FromMinutes(1));

        await Started();

        Assert.Equal(TimeSpan.FromMinutes(1) - FakeSession.AlreadyRecorded, _recorder.StopsIn);
    }

    [Fact]
    public async Task StopAfterDoesNotCarryOverToTheNextRecording()
    {
        await Started();
        _recorder.SetStopAfter(TimeSpan.FromMinutes(1));
        await _recorder.StopAsync();

        await Started();
        _time.Advance(TimeSpan.FromHours(3));
        _recorder.CheckLimits();

        Assert.Null(_recorder.StopAfter);
        Assert.Equal(RecorderState.Recording, _recorder.State);
    }

    [Fact]
    public async Task ALongQuietIsWarnedOfAndThenEndsTheRecording()
    {
        _quietLimit = TimeSpan.FromMinutes(30);
        var warnings = new List<TimeSpan>();
        _recorder.QuietWarning += warnings.Add;
        await Started();

        _sessions[0].QuietFor = TimeSpan.FromMinutes(28);
        _recorder.CheckLimits();
        Assert.Empty(warnings);
        Assert.Null(_recorder.StopsForQuietIn);

        _sessions[0].QuietFor = TimeSpan.FromMinutes(29);
        _recorder.CheckLimits();
        _recorder.CheckLimits();
        Assert.Equal([TimeSpan.FromMinutes(1)], warnings);          // once
        Assert.Equal(TimeSpan.FromMinutes(1), _recorder.StopsForQuietIn);

        var finished = NextResult();
        _sessions[0].QuietFor = TimeSpan.FromMinutes(30);
        _recorder.CheckLimits();

        var result = await finished;
        Assert.True(result.Saved);
        Assert.Null(result.Error);
        Assert.Equal("Stopped after 30 minutes without sound.", result.Note);
    }

    [Fact]
    public async Task SoundAfterTheWarningCallsItOff()
    {
        _quietLimit = TimeSpan.FromMinutes(5);
        await Started();
        _sessions[0].QuietFor = TimeSpan.FromSeconds(250);
        _recorder.CheckLimits();
        Assert.NotNull(_recorder.StopsForQuietIn);

        _sessions[0].QuietFor = TimeSpan.Zero;
        _recorder.CheckLimits();

        Assert.Null(_recorder.StopsForQuietIn);
        Assert.Equal(RecorderState.Recording, _recorder.State);
    }

    [Fact]
    public async Task KeepRecordingStartsTheQuietAfresh()
    {
        _quietLimit = TimeSpan.FromMinutes(5);
        await Started();
        _sessions[0].QuietFor = TimeSpan.FromSeconds(270);
        _recorder.CheckLimits();

        _recorder.KeepRecording();

        Assert.Null(_recorder.StopsForQuietIn);
        Assert.Equal(TimeSpan.Zero, _sessions[0].QuietFor);
    }

    [Fact]
    public async Task ARecordingWithoutSoundIsNeverEndedForQuiet()
    {
        _quietLimit = TimeSpan.FromMinutes(5);
        _audio = [];
        await Started();

        _sessions[0].QuietFor = TimeSpan.FromHours(1);
        _recorder.CheckLimits();

        Assert.Equal(RecorderState.Recording, _recorder.State);
    }

    [Fact]
    public async Task ANameChosenBeforehandIsUsedForOneRecordingOnly()
    {
        Assert.True(_recorder.TrySetName("weekly sync", out _));

        await Started();
        var first = await _recorder.StopAsync();
        await Started();
        var second = await _recorder.StopAsync();

        Assert.Equal(_folder.File("weekly sync.mkv"), first!.Path);
        Assert.Equal(_folder.File("automatic.mkv"), second!.Path);
    }

    [Fact]
    public async Task RenamingDuringARecordingTakesEffectWhenItEndsWithoutOverwriting()
    {
        _folder.Create("review.mkv", "earlier");
        await Started();

        Assert.True(_recorder.TrySetName("review", out _));
        var result = await _recorder.StopAsync();

        Assert.Equal(_folder.File("review_2.mkv"), result!.Path);
        Assert.True(result.Saved);
        Assert.False(File.Exists(_folder.File("automatic.mkv")));
        Assert.Equal("earlier", File.ReadAllText(_folder.File("review.mkv")));
    }

    [Fact]
    public void ABadNameIsRefusedAndNothingChanges()
    {
        Assert.False(_recorder.TrySetName("a<b", out var error));

        Assert.NotEmpty(error);
        Assert.Null(_recorder.NextName);
    }

    [Fact]
    public async Task ARecordingThatFailsIsEndedAndSaysWhy()
    {
        await Started();
        var finished = NextResult();

        _sessions[0].Fail("FFmpeg stopped unexpectedly.");
        var result = await finished;

        Assert.Equal("FFmpeg stopped unexpectedly.", result.Error);
        Assert.Equal(RecorderState.Idle, _recorder.State);
        Assert.True(_sessions[0].Disposed);
    }

    [Fact]
    public async Task ARecordingThatCannotStartSaysWhyAndKeepsTheChosenName()
    {
        _recorder.TrySetName("keep me", out _);
        _startError = "no camera";

        Assert.Equal("no camera", await _recorder.StartAsync());

        Assert.Equal(RecorderState.Idle, _recorder.State);
        Assert.Equal("keep me.mkv", _recorder.NextName);
        Assert.True(_sessions[0].Disposed);
    }

    [Fact]
    public async Task AProblemFoundBeforeStartingIsReturned()
    {
        _planError = "FFmpeg was not found.";

        Assert.Equal("FFmpeg was not found.", await _recorder.StartAsync());
        Assert.Empty(_sessions);
    }

    [Fact]
    public async Task BeforeSleepTheRecordingIsFinishedUrgentlyBeforeTheCallReturns()
    {
        await Started();

        _recorder.StopForSleep();

        Assert.True(_sessions[0].StoppedUrgently);
        Assert.Equal(Recorder.SleepNote, Assert.Single(_results).Note);
        Assert.Equal(RecorderState.Idle, _recorder.State);
    }

    [Fact]
    public async Task WarningsFromTheRecordingReachTheInterface()
    {
        await Started();

        _sessions[0].Warn("Now recording microphone from 'Array'.");

        Assert.Equal(["Now recording microphone from 'Array'."], _warnings);
    }
}
