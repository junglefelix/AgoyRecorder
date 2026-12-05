using System.IO;
using AgoyRecorder.App.Services;
using AgoyRecorder.Core.Audio;
using AgoyRecorder.Core.Recording;
using AgoyRecorder.Core.Settings;

namespace AgoyRecorder.App.ViewModels;

/// <summary>The settings window works on a copy of the settings, which Save puts into use.</summary>
public sealed class SettingsViewModel : ObservableObject
{
    static readonly int[] CommonFrameRates = [5, 10, 15, 20, 30, 60];
    static readonly int[] CommonBitrates = [96, 128, 160, 192, 256, 320];
    static readonly int[] CommonQuietMinutes = [0, 5, 15, 30, 60, 120];
    static readonly int[] CommonHeights = [0, 1080, 720];

    readonly SettingsService _settings;
    readonly ISystemInventory _system;
    readonly AppSettings _draft;
    string _ffmpegStatus = "";
    string _willUse = "";
    VideoEncoder? _encoder;             // what the choices lead to on this computer, once found out
    bool _willUseProblem;
    double _computerLevel, _microphoneLevel;
    bool _ffmpegUsable = true;
    int _check, _choosing;

    public SettingsViewModel(SettingsService settings, ISystemInventory system)
    {
        _settings = settings;
        _system = system;
        _draft = settings.Current.Clone();

        QuietChoices = Numbers(CommonQuietMinutes, _draft.StopAfterQuietMinutes,
            n => n == 0 ? "Never" : n == 60 ? "1 hour" : n % 60 == 0 ? $"{n / 60} hours" : $"{n} minutes");
        FrameRates = Numbers(CommonFrameRates, _draft.Fps, n => $"{n} per second");
        AudioBitrates = Numbers(CommonBitrates, _draft.AudioBitrateKbps, n => $"{n} kbit/s");
        Heights = Numbers(CommonHeights, _draft.MaxHeight, n => n == 0 ? "As captured" : $"At most {n} lines");
        ComputerDevices = Devices(AudioKind.Computer, _draft.ComputerDevice);
        Microphones = Devices(AudioKind.Microphone, _draft.Microphone);
    }

    /// <summary>Looks at what depends on FFmpeg; for when the window opens and when FFmpeg changes.</summary>
    public Task LookAsync() => Task.WhenAll(CheckFFmpegAsync(), ChooseEncoderAsync());

    // ----- general -----

    public string RecordingsFolder
    {
        get => _draft.RecordingsFolder;
        set
        {
            _draft.RecordingsFolder = value;
            Raise(nameof(RecordingsFolder));
        }
    }

    /// <summary>Empty to find FFmpeg automatically.</summary>
    public string FFmpegPath
    {
        get => _draft.FFmpegPath ?? "";
        set
        {
            string? path = string.IsNullOrWhiteSpace(value) ? null : value.Trim().Trim('"');
            if (path == _draft.FFmpegPath) return;
            _draft.FFmpegPath = path;
            Raise(nameof(FFmpegPath));
            _ = LookAsync();
        }
    }

    public string FFmpegStatus
    {
        get => _ffmpegStatus;
        private set => Set(ref _ffmpegStatus, value);
    }

    public bool FFmpegUsable
    {
        get => _ffmpegUsable;
        private set => Set(ref _ffmpegUsable, value);
    }

    public async Task CheckFFmpegAsync()
    {
        int check = ++_check;
        string? configured = _draft.FFmpegPath;
        FFmpegStatus = "Checking…";
        FFmpegUsable = true;
        var status = await Task.Run(() => _system.CheckFFmpeg(configured));
        if (check != _check) return;        // the path has changed again meanwhile
        FFmpegUsable = status.Ok;
        FFmpegStatus = status.Ok ? "Using " + status.Path : status.Problem!;
    }

    public IReadOnlyList<Choice<int>> QuietChoices { get; }

    public int StopAfterQuietMinutes
    {
        get => _draft.StopAfterQuietMinutes;
        set => _draft.StopAfterQuietMinutes = value;
    }

    // ----- ready-made choices -----

    public bool SmallFileChosen
    {
        get => _draft.Preset == QualityPreset.SmallFile;
        set { if (value) Apply(QualityPreset.SmallFile); }
    }

    public bool BalancedChosen
    {
        get => _draft.Preset == QualityPreset.Balanced;
        set { if (value) Apply(QualityPreset.Balanced); }
    }

    public bool HighQualityChosen
    {
        get => _draft.Preset == QualityPreset.HighQuality;
        set { if (value) Apply(QualityPreset.HighQuality); }
    }

    /// <summary>Whether something the preset set has been changed since.</summary>
    public bool PresetAdjusted => !QualityPresets.IsAsPreset(_draft);

    public void BackToPreset() => Apply(_draft.Preset);

    void Apply(QualityPreset preset)
    {
        QualityPresets.Apply(_draft, preset);
        RaiseAll();
    }

    // ----- codec -----

    public IReadOnlyList<Choice<VideoCodec>> Codecs { get; } =
    [
        new(VideoCodec.H264, "H.264"),
        new(VideoCodec.H265, "H.265 (HEVC)"),
        new(VideoCodec.Av1, "AV1")
    ];

    public VideoCodec Codec
    {
        get => _draft.Codec;
        set
        {
            if (value == _draft.Codec) return;
            _draft.Codec = value;
            _draft.Quality = null;          // a level chosen for one codec means little for another
            Raise(nameof(Codec), nameof(CodecExplanation), nameof(PresetAdjusted));
            _ = ChooseEncoderAsync();
        }
    }

    public string CodecExplanation => _draft.Codec switch
    {
        VideoCodec.H264 => "Plays on practically anything. Recommended for files you pass on to others.",
        VideoCodec.H265 => "Smaller files than H.264, often by a third. Some older players and web pages cannot show it.",
        _ => "The newest format, which only recent players show. Without a graphics chip that can encode it, it keeps the processor busy."
    };

    public IReadOnlyList<Choice<EncoderPreference>> Preferences { get; } =
    [
        new(EncoderPreference.Automatic, "Automatic (graphics chip if it can)"),
        new(EncoderPreference.Graphics, "Graphics chip"),
        new(EncoderPreference.Processor, "Processor")
    ];

    public EncoderPreference Preference
    {
        get => _draft.Encoder;
        set
        {
            if (value == _draft.Encoder) return;
            _draft.Encoder = value;
            _draft.Quality = null;
            Raise(nameof(Preference), nameof(PresetAdjusted));
            _ = ChooseEncoderAsync();
        }
    }

    /// <summary>Which encoder the two choices lead to here, or why there is none.</summary>
    public string WillUse
    {
        get => _willUse;
        private set => Set(ref _willUse, value);
    }

    public bool WillUseProblem
    {
        get => _willUseProblem;
        private set => Set(ref _willUseProblem, value);
    }

    public async Task ChooseEncoderAsync()
    {
        int choosing = ++_choosing;
        var (codec, preference, configured) = (_draft.Codec, _draft.Encoder, _draft.FFmpegPath);
        Chosen(null, "Finding out what this computer can do…", problem: false);
        EncoderSelection? selection;
        try
        {
            selection = await Task.Run(() =>
            {
                var ffmpeg = _system.CheckFFmpeg(configured);
                return ffmpeg.Ok
                    ? EncoderSelection.Choose(codec, preference, e => _system.CanEncode(ffmpeg.Path!, e))
                    : null;
            });
        }
        catch (Exception ex)
        {
            selection = new(null, null, "This computer's encoders could not be tried: " + ex.Message);
        }
        if (choosing != _choosing) return;

        if (selection == null) Chosen(null, "", problem: false);       // FFmpeg's own problem is shown elsewhere
        else if (selection.Encoder is not { } encoder) Chosen(null, selection.Error!, problem: true);
        else Chosen(encoder, $"Will use {encoder.Description}. {selection.Note}".TrimEnd(), problem: false);
    }

    void Chosen(VideoEncoder? encoder, string text, bool problem)
    {
        _encoder = encoder;
        WillUse = text;
        WillUseProblem = problem;
        // The limits first, so that the slider does not trim the value to the previous ones.
        Raise(nameof(QualityMinimum), nameof(QualityMaximum), nameof(Quality), nameof(QualityText),
            nameof(QualityHint), nameof(CanSetQuality));
    }

    // ----- fine adjustments -----

    public IReadOnlyList<Choice<int>> FrameRates { get; }

    public int Fps
    {
        get => _draft.Fps;
        set
        {
            _draft.Fps = value;
            Raise(nameof(PresetAdjusted));
        }
    }

    // Scales differ between encoders, so the level can only be set once the encoder is known.
    public bool CanSetQuality => _encoder != null;
    public int QualityMinimum => _encoder?.LowestQuality ?? 1;
    public int QualityMaximum => _encoder?.HighestQuality ?? 51;
    int UsualQuality => _encoder == null ? 0 : QualityPresets.Quality(_encoder, _draft.Preset);

    public int Quality
    {
        get => _encoder != null && _draft.Quality is { } own && _draft.QualityScale == RecordingPlanner.ScaleOf(_encoder)
            ? own
            : UsualQuality;
        set
        {
            if (_encoder == null || value == Quality) return;
            _draft.Quality = value == UsualQuality ? null : value;
            _draft.QualityScale = RecordingPlanner.ScaleOf(_encoder);
            Raise(nameof(Quality), nameof(QualityText), nameof(PresetAdjusted));
        }
    }

    public string QualityText => _encoder == null ? "" : Quality.ToString();

    public string QualityHint => _encoder == null
        ? "Lower is sharper and makes larger files."
        : $"Lower is sharper and makes larger files. The preset's value for this encoder is {UsualQuality}.";

    public IReadOnlyList<Choice<int>> AudioBitrates { get; }

    public int AudioBitrateKbps
    {
        get => _draft.AudioBitrateKbps;
        set
        {
            _draft.AudioBitrateKbps = value;
            Raise(nameof(PresetAdjusted));
        }
    }

    public IReadOnlyList<Choice<EncodingSpeed>> Speeds { get; } =
    [
        new(EncodingSpeed.Fast, "Fast: least work, larger files"),
        new(EncodingSpeed.Normal, "Normal"),
        new(EncodingSpeed.Thorough, "Thorough: more work, smaller files")
    ];

    public EncodingSpeed Speed
    {
        get => _draft.Speed;
        set
        {
            _draft.Speed = value;
            Raise(nameof(PresetAdjusted));
        }
    }

    public IReadOnlyList<Choice<int>> Heights { get; }

    public int MaxHeight
    {
        get => _draft.MaxHeight;
        set
        {
            _draft.MaxHeight = value;
            Raise(nameof(PresetAdjusted));
        }
    }

    public int WebcamDelayMs
    {
        get => _draft.WebcamDelayMs;
        set => _draft.WebcamDelayMs = Math.Clamp(value, 0, 1000);
    }

    // ----- sound -----

    public IReadOnlyList<Choice<DeviceChoice?>> ComputerDevices { get; }
    public IReadOnlyList<Choice<DeviceChoice?>> Microphones { get; }

    // The list entry rather than its value: a drop-down list cannot select a value of null.
    public Choice<DeviceChoice?>? ComputerDevice
    {
        get => ComputerDevices.FirstOrDefault(c => c.Value == _draft.ComputerDevice);
        set
        {
            if (value != null) _draft.ComputerDevice = value.Value;
        }
    }

    public Choice<DeviceChoice?>? Microphone
    {
        get => Microphones.FirstOrDefault(c => c.Value == _draft.Microphone);
        set
        {
            if (value != null) _draft.Microphone = value.Value;
        }
    }

    /// <summary>Both devices as chosen here, so that either can be tried before saving.</summary>
    public IReadOnlyList<AudioInput> ListeningInputs =>
        [new(AudioKind.Computer, _draft.ComputerDevice), new(AudioKind.Microphone, _draft.Microphone)];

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

    public void ShowLevels(AudioLevels levels)
    {
        ComputerLevel = MainViewModel.Meter(levels.Computer, ComputerLevel);
        MicrophoneLevel = MainViewModel.Meter(levels.Microphone, MicrophoneLevel);
    }

    // ----- shortcuts -----

    /// <summary>Written like "Ctrl+Alt+R"; empty for none.</summary>
    public string StartShortcut
    {
        get => _draft.StartShortcut;
        set
        {
            _draft.StartShortcut = value;
            Raise(nameof(StartShortcut), nameof(StartShortcutText));
        }
    }

    public string StopShortcut
    {
        get => _draft.StopShortcut;
        set
        {
            _draft.StopShortcut = value;
            Raise(nameof(StopShortcut), nameof(StopShortcutText));
        }
    }

    public string StartShortcutText => _draft.StartShortcut.Length == 0 ? "None" : _draft.StartShortcut;
    public string StopShortcutText => _draft.StopShortcut.Length == 0 ? "None" : _draft.StopShortcut;

    // ----- saving -----

    /// <returns>Null once saved, otherwise what has to be put right.</returns>
    public string? Save()
    {
        string folder = _draft.RecordingsFolder.Trim().Trim('"');
        if (folder.Length == 0) return "Choose a folder for the recordings.";
        if (!Path.IsPathFullyQualified(folder)) return "Give the whole path of the recordings folder, for example D:\\Recordings.";
        try { Directory.CreateDirectory(folder); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return $"The folder \"{folder}\" cannot be used: {ex.Message}";
        }
        _draft.RecordingsFolder = folder;

        foreach (var keys in new[] { _draft.StartShortcut, _draft.StopShortcut })
            if (keys.Length > 0 && Shortcut.Parse(keys) == null)
                return $"\"{keys}\" cannot be used as a shortcut. Use Ctrl or Alt with another key, or a function key.";

        // Only what this window edits is taken over; choices made in the main window meanwhile stay.
        return _settings.Update(s =>
        {
            s.RecordingsFolder = _draft.RecordingsFolder;
            s.FFmpegPath = _draft.FFmpegPath;
            s.StopAfterQuietMinutes = _draft.StopAfterQuietMinutes;
            s.Preset = _draft.Preset;
            s.Codec = _draft.Codec;
            s.Encoder = _draft.Encoder;
            s.Fps = _draft.Fps;
            s.Quality = _draft.Quality;
            s.QualityScale = _draft.QualityScale;
            s.AudioBitrateKbps = _draft.AudioBitrateKbps;
            s.Speed = _draft.Speed;
            s.MaxHeight = _draft.MaxHeight;
            s.WebcamDelayMs = _draft.WebcamDelayMs;
            s.ComputerDevice = _draft.ComputerDevice;
            s.Microphone = _draft.Microphone;
            s.StartShortcut = _draft.StartShortcut;
            s.StopShortcut = _draft.StopShortcut;
        });
    }

    // ----- lists -----

    static IReadOnlyList<Choice<int>> Numbers(int[] common, int current, Func<int, string> label) =>
        common.Append(current).Distinct().Order().Select(n => new Choice<int>(n, label(n))).ToList();

    IReadOnlyList<Choice<DeviceChoice?>> Devices(AudioKind kind, DeviceChoice? saved)
    {
        IReadOnlyList<AudioDevice> devices;
        try { devices = _system.AudioDevices(kind); }
        catch (Exception) { devices = []; }

        var standard = devices.FirstOrDefault(d => d.IsDefault);
        var choices = new List<Choice<DeviceChoice?>>
        {
            new(null, standard == null ? "Windows default" : $"Windows default ({standard.Name})")
        };
        // The saved choice stands for its device even if the id has changed since.
        var match = saved == null
            ? null
            : devices.FirstOrDefault(d => d.Id == saved.Id) ?? devices.FirstOrDefault(d => d.Name == saved.Name);
        choices.AddRange(devices.Select(d => new Choice<DeviceChoice?>(d == match ? saved : d.AsChoice(), d.Name)));
        if (saved != null && match == null)
            choices.Add(new(saved, $"{saved.Name} (not connected)"));
        return choices;
    }
}
