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

    readonly SettingsService _settings;
    readonly ISystemInventory _system;
    readonly AppSettings _draft;
    string _ffmpegStatus = "";
    double _computerLevel, _microphoneLevel;
    bool _ffmpegUsable = true;
    int _check;

    public SettingsViewModel(SettingsService settings, ISystemInventory system)
    {
        _settings = settings;
        _system = system;
        _draft = settings.Current.Clone();

        FrameRates = Numbers(CommonFrameRates, _draft.Fps, n => $"{n} per second");
        AudioBitrates = Numbers(CommonBitrates, _draft.AudioBitrateKbps, n => $"{n} kbit/s");
        ComputerDevices = Devices(AudioKind.Computer, _draft.ComputerDevice);
        Microphones = Devices(AudioKind.Microphone, _draft.Microphone);
    }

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
            _ = CheckFFmpegAsync();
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

    // ----- video -----

    public IReadOnlyList<Choice<int>> FrameRates { get; }

    public int Fps
    {
        get => _draft.Fps;
        set => _draft.Fps = value;
    }

    public IReadOnlyList<Choice<VideoEncoder>> Encoders { get; } =
    [
        new(VideoEncoder.H264Qsv, "H.264 on Intel graphics"),
        new(VideoEncoder.X264, "H.264 on the processor")
    ];

    public VideoEncoder Encoder
    {
        get => _draft.Encoder;
        set => _draft.Encoder = value;
    }

    public int Quality
    {
        get => _draft.Quality;
        set
        {
            _draft.Quality = value;
            Raise(nameof(Quality));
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
    public IReadOnlyList<Choice<int>> AudioBitrates { get; }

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

    public int AudioBitrateKbps
    {
        get => _draft.AudioBitrateKbps;
        set => _draft.AudioBitrateKbps = value;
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

        // Only what this window edits is taken over; choices made in the main window meanwhile stay.
        return _settings.Update(s =>
        {
            s.RecordingsFolder = _draft.RecordingsFolder;
            s.FFmpegPath = _draft.FFmpegPath;
            s.Fps = _draft.Fps;
            s.Encoder = _draft.Encoder;
            s.Quality = _draft.Quality;
            s.WebcamDelayMs = _draft.WebcamDelayMs;
            s.ComputerDevice = _draft.ComputerDevice;
            s.Microphone = _draft.Microphone;
            s.AudioBitrateKbps = _draft.AudioBitrateKbps;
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
