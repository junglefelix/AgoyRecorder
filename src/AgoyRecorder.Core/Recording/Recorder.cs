namespace AgoyRecorder.Core.Recording;

public enum RecorderState { Idle, Starting, Recording, Stopping }

/// <param name="Path">Where the recording ended up.</param>
/// <param name="Saved">Whether there is a file with something in it there.</param>
/// <param name="Error">Why the recording ended by itself because something went wrong.</param>
/// <param name="Note">Why the recording was stopped without anyone asking, when nothing went wrong.</param>
public sealed record RecordingResult(string Path, bool Saved, string? Error, string? Note = null);

/// <summary>
/// What a user interface talks to: starting and stopping, elapsed time, "stop after" and naming.
/// Events are raised on background threads.
/// </summary>
public sealed class Recorder : IDisposable
{
    static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(500);
    static readonly TimeSpan SleepWait = TimeSpan.FromSeconds(2);
    internal const string SleepNote = "Stopped because the computer was going to sleep.";
    static readonly TimeSpan QuietNotice = TimeSpan.FromMinutes(1);    // warning before stopping for quiet

    readonly Func<string?, PlanResult> _plan;
    readonly Func<RecordingRequest, IRecordingSession> _create;
    readonly TimeProvider _time;
    readonly Action<string> _log;
    readonly SemaphoreSlim _gate = new(1, 1);

    IRecordingSession? _session;
    ITimer? _timer;
    long _startedAt, _stopAfterFrom;
    TimeSpan? _quietLimit;
    bool _quietWarned;

    /// <param name="plan">Turns a wanted file name (or null) into a recording, using the current settings.</param>
    public Recorder(Func<string?, PlanResult> plan, Action<string> log)
        : this(plan, request => new RecordingSession(request, log), TimeProvider.System, log)
    {
    }

    internal Recorder(Func<string?, PlanResult> plan, Func<RecordingRequest, IRecordingSession> create,
        TimeProvider time, Action<string> log)
    {
        _plan = plan;
        _create = create;
        _time = time;
        _log = log;
    }

    /// <summary>The state, the names or "stop after" changed.</summary>
    public event Action? Changed;

    public event Action<string>? Warning;

    /// <summary>
    /// It has been quiet for long: the recording ends after the time given unless there is sound
    /// again or <see cref="KeepRecording"/> is called.
    /// </summary>
    public event Action<TimeSpan>? QuietWarning;

    /// <summary>A recording has ended, for whatever reason.</summary>
    public event Action<RecordingResult>? Finished;

    public RecorderState State { get; private set; }

    /// <summary>The file being written now.</summary>
    public string? CurrentFile { get; private set; }

    /// <summary>The name chosen for the next recording, or null for an automatic one.</summary>
    public string? NextName { get; private set; }

    /// <summary>The name the current recording gets when it ends, or null to keep its own.</summary>
    public string? NewName { get; private set; }

    /// <summary>How long to record before stopping, or null to record until stopped.</summary>
    public TimeSpan? StopAfter { get; private set; }

    public TimeSpan Elapsed =>
        State is RecorderState.Recording or RecorderState.Stopping ? _time.GetElapsedTime(_startedAt) : TimeSpan.Zero;

    /// <summary>Time left until "stop after" ends the current recording.</summary>
    public TimeSpan? StopsIn
    {
        get
        {
            if (State != RecorderState.Recording || StopAfter is not { } after) return null;
            var left = after - _time.GetElapsedTime(_stopAfterFrom);
            return left > TimeSpan.Zero ? left : TimeSpan.Zero;
        }
    }

    /// <summary>Time left until quiet ends the recording, once that has been warned of.</summary>
    public TimeSpan? StopsForQuietIn =>
        State == RecorderState.Recording && _quietWarned && _quietLimit is { } limit && _session is { } session
            ? TimeSpan.FromTicks(Math.Max(0, (limit - session.QuietFor).Ticks))
            : null;

    /// <summary>Goes on recording although it has been quiet.</summary>
    public void KeepRecording()
    {
        _session?.ResetQuiet();
        _quietWarned = false;
        Changed?.Invoke();
    }

    /// <returns>Null once recording, otherwise why it could not start.</returns>
    public async Task<string?> StartAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (State != RecorderState.Idle) return "A recording is already running.";
            // Starting takes a moment, so it never happens on the caller's thread.
            return await Task.Run(Start).ConfigureAwait(false);
        }
        finally { _gate.Release(); }
    }

    string? Start()
    {
        SetState(RecorderState.Starting);
        IRecordingSession? session = null;
        try
        {
            var plan = _plan(NextName);
            foreach (var warning in plan.Warnings) Warn(warning);
            if (plan.Request is not { } request) return Abandon(plan.Error ?? "Recording cannot start.");

            session = _create(request);
            var started = session;
            session.Warning += Warn;
            session.Failed += reason => _ = Task.Run(() => EndAsync(started, error: reason));
            var recorded = session.Start();

            _session = session;
            _quietLimit = request.Audio.Count > 0 ? request.StopAfterQuiet : null;
            _quietWarned = false;
            CurrentFile = request.OutputPath;
            NextName = null;
            // Time is counted from where the file begins, which is a little before now.
            _startedAt = _stopAfterFrom = _time.GetTimestamp() - (long)(recorded.TotalSeconds * _time.TimestampFrequency);
            SetState(RecorderState.Recording);
            _timer = _time.CreateTimer(_ => CheckLimits(), null, TickInterval, TickInterval);
            return null;
        }
        catch (Exception ex)
        {
            session?.Dispose();
            return Abandon(ex.Message);
        }
    }

    string Abandon(string error)
    {
        _log("could not start: " + error);
        NewName = null;
        SetState(RecorderState.Idle);
        return error;
    }

    /// <returns>The finished recording, or null if nothing was being recorded.</returns>
    public Task<RecordingResult?> StopAsync() => EndAsync(only: null);

    /// <param name="only">End only this recording, in case another has started meanwhile.</param>
    async Task<RecordingResult?> EndAsync(IRecordingSession? only, string? error = null, string? note = null)
    {
        RecordingResult? result = null;
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (only == null || ReferenceEquals(only, _session))
                result = await Task.Run(() => Finish(urgent: false, error, note)).ConfigureAwait(false);
        }
        finally { _gate.Release(); }
        Report(result);
        return result;
    }

    /// <summary>
    /// Saves the recording before the computer sleeps. Windows allows very little time,
    /// so this returns only when the file is finished.
    /// </summary>
    public void StopForSleep() => StopNow(urgent: true, SleepWait, SleepNote);

    /// <summary>The same when the user is signing out or Windows is shutting down.</summary>
    public void StopForShutdown() => StopNow(urgent: true, SleepWait, note: null);

    void StopNow(bool urgent, TimeSpan wait, string? note)
    {
        if (!_gate.Wait(wait)) return;
        RecordingResult? result;
        try { result = Finish(urgent, error: null, note); }
        finally { _gate.Release(); }
        Report(result);
    }

    RecordingResult? Finish(bool urgent, string? error, string? note)
    {
        if (_session is not { } session) return null;
        SetState(RecorderState.Stopping);
        _timer?.Dispose();
        _timer = null;
        try
        {
            session.Stop(urgent);
            session.Dispose();
        }
        catch (Exception ex)
        {
            _log("stopping: " + ex);
            error ??= "The recording did not stop cleanly: " + ex.Message;
        }

        string path = CurrentFile!;
        if (NewName != null) path = Rename(path, NewName);
        var file = new FileInfo(path);
        var result = new RecordingResult(path, file.Exists && file.Length > 0, error, note);

        _session = null;
        CurrentFile = null;
        NewName = null;
        _quietWarned = false;
        StopAfter = null;           // "stop after" belongs to one recording
        SetState(RecorderState.Idle);
        return result;
    }

    string Rename(string path, string name)
    {
        if (!File.Exists(path) || string.Equals(Path.GetFileName(path), name, StringComparison.OrdinalIgnoreCase))
            return path;
        try
        {
            string target = RecordingNames.Unique(Path.GetDirectoryName(path)!, name);
            File.Move(path, target);
            return target;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Warn($"The recording could not be renamed ({ex.Message}). It is saved as \"{path}\".");
            return path;
        }
    }

    void Report(RecordingResult? result)
    {
        if (result == null) return;
        _log($"finished: {result.Path} saved={result.Saved}{(result.Error == null ? "" : Environment.NewLine + result.Error)}");
        Finished?.Invoke(result);
    }

    /// <summary>
    /// While idle, "stop after" applies to the next recording, counted from its start.
    /// While recording, it is counted from now.
    /// </summary>
    public void SetStopAfter(TimeSpan? after)
    {
        StopAfter = after;
        _stopAfterFrom = _time.GetTimestamp();
        Changed?.Invoke();
    }

    /// <summary>Ends the recording when "stop after" or a long quiet says so.</summary>
    internal void CheckLimits()
    {
        if (_session is not { } session) return;
        if (StopsIn <= TimeSpan.Zero) _ = EndAsync(session);
        else if (_quietLimit is { } limit && State == RecorderState.Recording) CheckQuiet(session, limit);
    }

    void CheckQuiet(IRecordingSession session, TimeSpan limit)
    {
        var quiet = session.QuietFor;
        var notice = limit > QuietNotice * 2 ? QuietNotice : limit / 2;
        if (quiet >= limit)
            _ = EndAsync(session, note: QuietNote(limit));
        else if (quiet >= limit - notice)
        {
            if (_quietWarned) return;
            _quietWarned = true;
            _log($"quiet for {quiet.TotalSeconds:F0} s");
            QuietWarning?.Invoke(limit - quiet);
            Changed?.Invoke();
        }
        else if (_quietWarned)
        {
            _quietWarned = false;
            Changed?.Invoke();
        }
    }

    internal static string QuietNote(TimeSpan limit) =>
        $"Stopped after {limit.TotalMinutes:0} {(limit.TotalMinutes == 1 ? "minute" : "minutes")} without sound.";

    /// <summary>Names the current recording, or the next one if idle. An empty name means automatic.</summary>
    public bool TrySetName(string input, out string error)
    {
        string? name = null;
        error = "";
        if (!string.IsNullOrWhiteSpace(input))
        {
            if (!RecordingNames.TryNormalize(input, out var normalized, out error)) return false;
            name = normalized;
        }
        if (State == RecorderState.Idle) NextName = name;
        else NewName = name;
        Changed?.Invoke();
        return true;
    }

    public AudioLevels TakeLevels() => _session?.TakeLevels() ?? default;

    /// <summary>One line of technical detail about the current recording.</summary>
    public string? Describe() => _session?.Describe();

    void SetState(RecorderState state)
    {
        State = state;
        Changed?.Invoke();
    }

    void Warn(string message)
    {
        _log("warning: " + message);
        Warning?.Invoke(message);
    }

    public void Dispose() => StopNow(urgent: false, TimeSpan.FromSeconds(30), note: null);
}
