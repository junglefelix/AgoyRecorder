namespace AgoyRecorder.Core.FFmpeg;

/// <param name="Problem">A message for the user, or null if this FFmpeg can be used.</param>
public sealed record FFmpegStatus(string? Path, string? Problem)
{
    public bool Ok => Problem == null;
}

/// <summary>Finds an FFmpeg that is able to record the screen.</summary>
public static class FFmpegLocator
{
    public const string EnvironmentVariable = "AGOY_FFMPEG";

    /// <param name="configured">The location from the settings, or null to search.</param>
    public static FFmpegStatus Check(string? configured) => Check(configured, AppContext.BaseDirectory,
        Environment.GetEnvironmentVariable(EnvironmentVariable), Environment.GetEnvironmentVariable("PATH"), Probe);

    /// <param name="probe">Returns what is wrong with an FFmpeg, or null if nothing is.</param>
    internal static FFmpegStatus Check(string? configured, string appFolder, string? environment, string? searchPath,
        Func<string, string?> probe)
    {
        // A location the user chose is never silently replaced by another one.
        if (!string.IsNullOrWhiteSpace(configured))
            return File.Exists(configured)
                ? new(configured, probe(configured))
                : new(null, $"FFmpeg was not found at \"{configured}\".");

        FFmpegStatus? unusable = null;
        foreach (var path in Candidates(appFolder, environment, searchPath).Where(File.Exists))
        {
            var status = new FFmpegStatus(path, probe(path));
            if (status.Ok) return status;
            unusable ??= status;
        }
        return unusable ?? new(null,
            $"FFmpeg was not found. Put ffmpeg.exe in \"{System.IO.Path.Combine(appFolder, "ffmpeg")}\", " +
            "or set its location in the settings.");
    }

    static IEnumerable<string> Candidates(string appFolder, string? environment, string? searchPath)
    {
        if (!string.IsNullOrWhiteSpace(environment)) yield return environment;
        yield return System.IO.Path.Combine(appFolder, "ffmpeg", "bin", "ffmpeg.exe");
        yield return System.IO.Path.Combine(appFolder, "ffmpeg", "ffmpeg.exe");
        yield return System.IO.Path.Combine(appFolder, "ffmpeg.exe");
        foreach (var folder in (searchPath ?? "").Split(System.IO.Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            yield return System.IO.Path.Combine(folder.Trim().Trim('"'), "ffmpeg.exe");
    }

    static string? Probe(string path)
    {
        try
        {
            var run = ProcessRunner.Run(path, ["-hide_banner", "-h", "filter=gfxcapture"], TimeSpan.FromSeconds(15));
            return run.Lines.Any(l => l.Contains("dup_frames"))
                ? null
                : $"FFmpeg at \"{path}\" is too old to record the screen. A build from after October 2026 is needed.";
        }
        catch (Exception ex)
        {
            return $"FFmpeg at \"{path}\" cannot be started: {ex.Message}";
        }
    }
}
