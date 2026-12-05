using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml;
using System.Xml.Linq;

namespace AgoyRecorder.Core.Settings;

/// <param name="Problem">A message for the user if the saved settings could not be used.</param>
public sealed record LoadedSettings(AppSettings Settings, string? Problem);

/// <summary>Settings live in a file in the application folder, so that they travel with it.</summary>
public sealed class SettingsStore(string folder)
{
    public const string FileName = "settings.json";
    public const string OldFileName = "AppConfig.xml";

    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public string FilePath => Path.Combine(folder, FileName);

    public LoadedSettings Load()
    {
        if (!File.Exists(FilePath)) return new(FirstRun(), null);
        try
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json) ?? new();
            return new(settings.Sanitize(), null);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            string copy = FilePath + ".bad";
            try { File.Copy(FilePath, copy, true); }
            catch (Exception copying) when (copying is IOException or UnauthorizedAccessException) { copy = FilePath; }
            return new(new AppSettings(),
                $"The settings could not be read, so the defaults are used. The unreadable file is \"{copy}\". ({ex.Message})");
        }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(folder);
        string temporary = FilePath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(settings, Json));
        File.Move(temporary, FilePath, true);       // never leaves a half written file behind
    }

    // With no settings yet, take the recordings folder from the old application's file, once.
    AppSettings FirstRun()
    {
        var settings = new AppSettings();
        if (ReadOldRecordingsFolder(Path.Combine(folder, OldFileName)) is not { } recordings) return settings;
        settings.RecordingsFolder = recordings;
        try { Save(settings); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return settings;
    }

    public static string? ReadOldRecordingsFolder(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            // The old application declared UTF-16 but wrote UTF-8, so read the text first and parse that.
            var xml = XDocument.Parse(File.ReadAllText(path));
            string? recordings = xml.Root?.Element("RecordingBaseDir")?.Value.Trim();
            return string.IsNullOrEmpty(recordings) ? null : recordings;
        }
        catch (Exception ex) when (ex is XmlException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
