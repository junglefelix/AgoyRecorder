using System.Globalization;

namespace AgoyRecorder.Core.Recording;

public static class RecordingNames
{
    public const string Extension = ".mkv";
    const int LongestName = 200;

    static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    public static string Default(DateTime now) =>
        "Rec_" + now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture) + Extension;

    /// <summary>Turns what the user typed into a usable MKV file name, or says what is wrong with it.</summary>
    public static bool TryNormalize(string input, out string name, out string error)
    {
        name = "";
        string stem = input.Trim();
        if (stem.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) ||
            stem.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
            stem = stem[..^4];
        stem = stem.TrimEnd(' ', '.');

        if (stem.Length == 0) error = "Enter a file name.";
        else if (stem.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            error = "A file name cannot contain any of these: \\ / : * ? \" < > |";
        else if (Reserved.Contains(stem.Split('.')[0].TrimEnd())) error = $"\"{stem}\" is a name Windows reserves.";
        else if (stem.Length > LongestName) error = "The file name is too long.";
        else
        {
            name = stem + Extension;
            error = "";
            return true;
        }
        return false;
    }

    /// <summary>A path in the folder that does not exist yet: existing files are never overwritten.</summary>
    public static string Unique(string folder, string name)
    {
        string path = Path.Combine(folder, name);
        string stem = Path.GetFileNameWithoutExtension(name), extension = Path.GetExtension(name);
        for (int n = 2; File.Exists(path) || Directory.Exists(path); n++)
            path = Path.Combine(folder, $"{stem}_{n}{extension}");
        return path;
    }
}
