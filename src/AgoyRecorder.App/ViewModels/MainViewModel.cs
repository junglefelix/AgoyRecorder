using System.Collections.ObjectModel;
using System.IO;
using AgoyRecorder.App.Services;
using AgoyRecorder.Core.Audio;
using AgoyRecorder.Core.Recording;
using AgoyRecorder.Core.Settings;
using AgoyRecorder.Core.Video;

namespace AgoyRecorder.App.ViewModels;

/// <summary>
/// What the main window and the tray menu show and do. Everything here runs on the interface
/// thread; the recorder's events are brought over to it.
/// </summary>
public sealed class MainViewModel : ObservableObject
{
    const string Automatic = "<automatic>";
    const int WarningsShown = 3;
    const double MeterRange = 60;           // dB below full scale
    const double MeterFall = 0.07;          // per tick, so a short sound can be seen

    static readonly Choice<SoundSources>[] SoundChoices =
    [
        new(new(true, true), "Computer + Mic"),
        new(new(true, false), "Computer only"),
        new(new(false, true), "Mic only")
    ];

    readonly Recorder _recorder;
    readonly SettingsService _settings;
    readonly ISystemInventory _system;
    readonly Action<string> _log;
    readonly List<string> _warnings = [];

    IReadOnlyList<MonitorInfo> _monitors = [];
    IReadOnlyList<string>? _webcams;            // null until they have been listed
    VideoChoice? _selectedVideo;
    string? _ffmpegProblem, _checkedFFmpeg;
    Notice? _notice;
    double _computerLevel, _microphoneLevel;
    string _elapsedText = Format(TimeSpan.Zero);
    string? _stopsInText, _quietText;
    bool _refreshing, _fillingVideo;

    /// <param name="post">Runs an action on the interface thread, later.</param>
    public MainViewModel(Recorder recorder, SettingsService settings, ISystemInventory system,
        Action<Action> post, Action<string> log)
    {
        _recorder = recorder;
        _settings = settings;
        _system = system;
        _log = log;
        recorder.Changed += () => post(OnRecorderChanged);
        recorder.Warning += message => post(() => Warn(message));
        recorder.QuietWarning += left => post(() => OnQuiet(left));
        recorder.Finished += result => post(() => OnFinished(result));
        settings.Changed += OnSettingsChanged;
        _checkedFFmpeg = settings.Current.FFmpegPath;
        if (settings.LoadProblem != null) Warn(settings.LoadProblem);
    }

    /// <summary>Something the user must not miss.</summary>
    public event Action<Problem>? ProblemFound;

    /// <summary>Something worth a tray notification if the window is not in view.</summary>
    public event Action<string, string>? Notification;

    // ----- state -----

    public RecorderState State => _recorder.State;
    public bool IsIdle => State == RecorderState.Idle;
    public bool IsRecording => State == RecorderState.Recording;

    public string StatusText => State switch
    {
        RecorderState.Starting => "Starting…",
        RecorderState.Recording => "Recording",
        RecorderState.Stopping => "Saving…",
        _ => FFmpegProblem == null ? "Ready" : "Not ready"
    };

    public string ButtonText => State switch
    {
        RecorderState.Starting => "Starting…",
        RecorderState.Recording => "Stop recording",
        RecorderState.Stopping => "Saving…",
        _ => "Start recording"
    };

    public bool CanToggle => State is RecorderState.Idle or RecorderState.Recording;

    public string? StartShortcutText => Nothing(_settings.Current.StartShortcut);
    public string? StopShortcutText => Nothing(_settings.Current.StopShortcut);

    /// <summary>What the button does and which keys do the same.</summary>
    public string ToggleHint => (IsRecording ? StopShortcutText : StartShortcutText) is { } keys
        ? $"{ButtonText} ({keys} from any program)"
        : ButtonText;

    static string? Nothing(string text) => text.Length == 0 ? null : text;

    public string ElapsedText
    {
        get => _elapsedText;
        private set => Set(ref _elapsedText, value);
    }

    /// <summary>Why recording is impossible, or null if FFmpeg is fine.</summary>
    public string? FFmpegProblem
    {
        get => _ffmpegProblem;
        private set
        {
            if (Set(ref _ffmpegProblem, value)) Raise(nameof(StatusText), nameof(HasFFmpegProblem));
        }
    }

    public bool HasFFmpegProblem => FFmpegProblem != null;

    public Notice? Notice
    {
        get => _notice;
        private set
        {
            if (Set(ref _notice, value)) Raise(nameof(HasNotice));
        }
    }

    public bool HasNotice => Notice != null;

    public void DismissNotice()
    {
        _warnings.Clear();
        Notice = null;
    }

    // ----- starting and stopping -----

    public Task ToggleAsync() => State switch
    {
        RecorderState.Idle => StartAsync(),
        RecorderState.Recording => StopAsync(),
        _ => Task.CompletedTask
    };

    public async Task StartAsync()
    {
        if (!IsIdle) return;
        DismissNotice();
        if (await _recorder.StartAsync() is not { } error) return;

        var lines = error.Split('\n', 2);
        ProblemFound?.Invoke(new Problem("The recording could not start", lines[0].Trim(),
            lines.Length > 1 ? lines[1].Trim() : null));
        await CheckFFmpegAsync();
    }

    public Task StopAsync() => _recorder.StopAsync();

    /// <summary>A shortcut has been pressed.</summary>
    public Task DoAsync(ShortcutAction action) => action switch
    {
        ShortcutAction.Start => StartAsync(),
        ShortcutAction.Stop => IsIdle ? Task.CompletedTask : StopAsync(),
        _ => ToggleAsync()
    };

    // ----- quiet -----

    /// <summary>Set while a recording is about to be ended because there is nothing to hear.</summary>
    public string? QuietText
    {
        get => _quietText;
        private set
        {
            if (Set(ref _quietText, value)) Raise(nameof(HasQuietWarning));
        }
    }

    public bool HasQuietWarning => QuietText != null;

    public void KeepRecording() => _recorder.KeepRecording();

    void OnQuiet(TimeSpan left) => Notification?.Invoke("Nothing to hear",
        $"The recording stops in {Math.Ceiling(left.TotalSeconds)} seconds. Open Agoy Recorder to keep it going.");

    void OnRecorderChanged()
    {
        Raise(nameof(State), nameof(IsIdle), nameof(IsRecording), nameof(StatusText), nameof(ButtonText),
            nameof(ToggleHint), nameof(CanToggle), nameof(FileNameText), nameof(FileNameHint), nameof(SelectedStopAfter));
        UpdateTimes();
    }

    /// <summary>Shows a warning in the window, and by the clock if the window is not in view.</summary>
    public void Warn(string message)
    {
        _log("shown: " + message);
        _warnings.Remove(message);          // said again rather than twice
        _warnings.Add(message);
        Notice = new Notice(NoticeKind.Warning, string.Join("\n", _warnings.TakeLast(WarningsShown)));
        Notification?.Invoke("Agoy Recorder", message);
    }

    void OnFinished(RecordingResult result)
    {
        string name = Path.GetFileName(result.Path);
        if (result.Error != null)
        {
            Notice = result.Saved
                ? new Notice(NoticeKind.Warning, $"The recording ended early. Saved {name}", result.Path)
                : new Notice(NoticeKind.Warning, "The recording failed and nothing was saved.");
            ProblemFound?.Invoke(new Problem("The recording stopped unexpectedly",
                result.Saved ? $"What was recorded up to then is saved in:\n{result.Path}" : "Nothing could be saved.",
                result.Error));
        }
        else if (result.Saved)
        {
            // Warnings from during the recording stay in view; why it ended and the file are added.
            var lines = _warnings.TakeLast(WarningsShown - 1).ToList();
            if (result.Note != null) lines.Add(result.Note);
            var kind = lines.Count == 0 ? NoticeKind.Info : NoticeKind.Warning;
            lines.Add($"Saved {name}");
            Notice = new Notice(kind, string.Join("\n", lines), result.Path);
            Notification?.Invoke("Recording saved", result.Note == null ? name : $"{result.Note}\n{name}");
        }
        else Notice = new Notice(NoticeKind.Warning, "Nothing was recorded.");
        _warnings.Clear();
    }

    /// <summary>Call several times a second while anything is in view.</summary>
    /// <param name="listening">What the level monitor hears while nothing is being recorded.</param>
    public void Tick(AudioLevels listening)
    {
        var levels = IsRecording ? _recorder.TakeLevels() : listening;
        ComputerLevel = Meter(levels.Computer, ComputerLevel);
        MicrophoneLevel = Meter(levels.Microphone, MicrophoneLevel);
        UpdateTimes();
    }

    void UpdateTimes()
    {
        ElapsedText = Format(_recorder.Elapsed);
        StopsInText = _recorder.StopsIn is { } left ? "Stops in " + Countdown(left) : null;
        QuietText = _recorder.StopsForQuietIn is { } quiet
            ? $"Nothing has been played or said for a while. The recording stops in {Countdown(quiet)}."
            : null;
    }

    static string Countdown(TimeSpan left) => Format(TimeSpan.FromSeconds(Math.Ceiling(left.TotalSeconds)));

    static string Format(TimeSpan time) => $"{(int)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}";

    /// <summary>0 to 1 on a decibel scale, falling gently.</summary>
    internal static double Meter(float peak, double previous)
    {
        double now = peak <= 0 ? 0 : Math.Clamp(1 + 20 * Math.Log10(peak) / MeterRange, 0, 1);
        return Math.Max(now, previous - MeterFall);
    }

    // ----- picture -----

    public ObservableCollection<VideoChoice> VideoChoices { get; } = [];

    public VideoChoice? SelectedVideo
    {
        get => _selectedVideo;
        set
        {
            // The list clearing itself while being refilled is not a choice by the user.
            if (_fillingVideo || value == null || value == _selectedVideo) return;
            _selectedVideo = value;
            Save(s =>
            {
                s.VideoKind = value.Kind;
                s.VideoName = value.Name;
            });
        }
    }

    /// <summary>Looks again at which monitors and webcams are connected.</summary>
    public async Task RefreshSourcesAsync()
    {
        if (_refreshing) return;
        _refreshing = true;
        try
        {
            var settings = _settings.Current;
            _monitors = await Task.Run(_system.Monitors);
            FillVideoChoices();
            var webcams = await Task.Run(() =>
            {
                var ffmpeg = _system.CheckFFmpeg(settings.FFmpegPath);
                return ffmpeg.Ok ? _system.Webcams(ffmpeg.Path!) : null;
            });
            _webcams = webcams;
            FillVideoChoices();
        }
        catch (Exception ex)
        {
            _log("looking for video sources: " + ex);
        }
        finally { _refreshing = false; }
    }

    void FillVideoChoices()
    {
        var settings = _settings.Current;
        var choices = new List<VideoChoice>();
        for (int i = 0; i < _monitors.Count; i++)
        {
            var m = _monitors[i];
            // The leftmost is saved as "no name", so that it stays the leftmost when monitors change.
            choices.Add(new VideoChoice(VideoSourceKind.Monitor, i == 0 ? null : m.Name,
                $"Monitor {i + 1} · {m.Width}×{m.Height}{(m.IsPrimary ? " · main" : "")}"));
        }
        foreach (var camera in _webcams ?? [])
            choices.Add(new VideoChoice(VideoSourceKind.Webcam, camera, "Webcam · " + camera));

        VideoChoice? selected;
        if (settings.VideoKind == VideoSourceKind.Monitor)
        {
            bool leftmost = settings.VideoName == null || settings.VideoName == _monitors.FirstOrDefault()?.Name;
            selected = choices.FirstOrDefault(c => c.Kind == VideoSourceKind.Monitor &&
                                                   c.Name == (leftmost ? null : settings.VideoName));
            if (selected == null && _monitors.Count > 0)
                choices.Add(selected = new VideoChoice(VideoSourceKind.Monitor, settings.VideoName,
                    $"{settings.VideoName} (not connected)"));
        }
        else
        {
            selected = choices.FirstOrDefault(c => c.Kind == VideoSourceKind.Webcam && c.Name == settings.VideoName);
            if (selected == null && settings.VideoName != null)
                choices.Add(selected = new VideoChoice(VideoSourceKind.Webcam, settings.VideoName,
                    $"Webcam · {settings.VideoName}{(_webcams == null ? "" : " (not connected)")}"));
        }

        _fillingVideo = true;
        try
        {
            if (!choices.SequenceEqual(VideoChoices))
            {
                VideoChoices.Clear();
                foreach (var choice in choices) VideoChoices.Add(choice);
            }
            _selectedVideo = selected;
            Raise(nameof(SelectedVideo));
        }
        finally { _fillingVideo = false; }
    }

    // ----- sound -----

    public IReadOnlyList<Choice<SoundSources>> AudioChoices
    {
        get
        {
            var current = CurrentSources;
            // Recording no sound at all is only offered to someone who has set it up by hand.
            return current is { Computer: false, Microphone: false }
                ? [.. SoundChoices, new Choice<SoundSources>(current, "No sound")]
                : SoundChoices;
        }
    }

    SoundSources CurrentSources => new(_settings.Current.RecordComputerAudio, _settings.Current.RecordMicrophone);

    public Choice<SoundSources>? SelectedAudio
    {
        get => AudioChoices.First(c => c.Value == CurrentSources);
        set
        {
            if (value == null || value.Value == CurrentSources) return;
            Save(s =>
            {
                s.RecordComputerAudio = value.Value.Computer;
                s.RecordMicrophone = value.Value.Microphone;
            });
        }
    }

    public bool RecordsComputer => _settings.Current.RecordComputerAudio;
    public bool RecordsMicrophone => _settings.Current.RecordMicrophone;

    public double ComputerLevel
    {
        get => _computerLevel;
        private set => Set(ref _computerLevel, value);
    }

    public double MicrophoneLevel
    {
        get => _microphoneLevel;
        private set => Set(ref _microphoneLevel, value);
    }

    /// <summary>The sources a level monitor should listen to.</summary>
    public IReadOnlyList<AudioInput> ListeningInputs
    {
        get
        {
            var settings = _settings.Current;
            var inputs = new List<AudioInput>();
            if (settings.RecordComputerAudio) inputs.Add(new(AudioKind.Computer, settings.ComputerDevice));
            if (settings.RecordMicrophone) inputs.Add(new(AudioKind.Microphone, settings.Microphone));
            return inputs;
        }
    }

    // ----- stop after -----

    public IReadOnlyList<Choice<TimeSpan?>> StopAfterChoices => Choices.StopAfter;

    public Choice<TimeSpan?>? SelectedStopAfter
    {
        get => Choices.StopAfter.FirstOrDefault(c => c.Value == _recorder.StopAfter);
        set
        {
            if (value != null && value.Value != _recorder.StopAfter) _recorder.SetStopAfter(value.Value);
        }
    }

    public string? StopsInText
    {
        get => _stopsInText;
        private set
        {
            if (Set(ref _stopsInText, value)) Raise(nameof(HasStopsInText));
        }
    }

    public bool HasStopsInText => StopsInText != null;

    // ----- file name -----

    public string FileNameText => IsIdle
        ? _recorder.NextName ?? Automatic
        : _recorder.NewName ?? Path.GetFileName(_recorder.CurrentFile) ?? Automatic;

    public string FileNameHint => IsIdle
        ? "The name of the next recording"
        : _recorder.NewName != null
            ? $"The file gets this name when the recording ends. Now writing {Path.GetFileName(_recorder.CurrentFile)}"
            : "The recording being written";

    /// <summary>What a rename starts from; empty for an automatic name.</summary>
    public string NameToEdit => IsIdle
        ? Path.GetFileNameWithoutExtension(_recorder.NextName) ?? ""
        : Path.GetFileNameWithoutExtension(_recorder.NewName ?? _recorder.CurrentFile) ?? "";

    public bool Rename(string input, out string error) => _recorder.TrySetName(input, out error);

    // ----- settings -----

    public string RecordingsFolder => _settings.Current.RecordingsFolder;

    public async Task CheckFFmpegAsync()
    {
        var configured = _settings.Current.FFmpegPath;
        try
        {
            FFmpegProblem = (await Task.Run(() => _system.CheckFFmpeg(configured))).Problem;
        }
        catch (Exception ex)
        {
            FFmpegProblem = "FFmpeg could not be checked: " + ex.Message;
        }
        if (FFmpegProblem != null) _log(FFmpegProblem);
    }

    void Save(Action<AppSettings> change)
    {
        if (_settings.Update(change) is { } problem) Warn(problem);
    }

    void OnSettingsChanged()
    {
        FillVideoChoices();
        Raise(nameof(AudioChoices), nameof(SelectedAudio), nameof(RecordsComputer), nameof(RecordsMicrophone),
            nameof(RecordingsFolder), nameof(StartShortcutText), nameof(StopShortcutText), nameof(ToggleHint));
        if (_settings.Current.FFmpegPath != _checkedFFmpeg)
        {
            _checkedFFmpeg = _settings.Current.FFmpegPath;
            _ = LookAgainAsync();
        }
    }

    /// <summary>Checks FFmpeg and looks for video sources; for startup and after FFmpeg changes.</summary>
    public async Task LookAgainAsync()
    {
        await CheckFFmpegAsync();
        _ = TryEncodersAsync();
        await RefreshSourcesAsync();
    }

    // Finding out which encoder works takes a moment, so it is done before the first recording asks.
    Task TryEncodersAsync()
    {
        var settings = _settings.Current;
        return Task.Run(() =>
        {
            try
            {
                var ffmpeg = _system.CheckFFmpeg(settings.FFmpegPath);
                if (!ffmpeg.Ok) return;
                var selection = EncoderSelection.Choose(settings.Codec, settings.Encoder,
                    e => _system.CanEncode(ffmpeg.Path!, e));
                _log("encoder: " + (selection.Encoder?.Description ?? selection.Error));
            }
            catch (Exception ex)
            {
                _log("trying the encoders: " + ex.Message);
            }
        });
    }
}
