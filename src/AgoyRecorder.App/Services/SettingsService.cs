using System.IO;
using AgoyRecorder.Core.Settings;

namespace AgoyRecorder.App.Services;

/// <summary>
/// The settings in use. <see cref="Current"/> is replaced, never changed, so a recording that is
/// being prepared on another thread sees one consistent set.
/// </summary>
public sealed class SettingsService
{
    readonly SettingsStore _store;
    volatile AppSettings _current;

    public SettingsService(SettingsStore store)
    {
        _store = store;
        (_current, LoadProblem) = store.Load();
    }

    /// <summary>Why the saved settings could not be used, if they could not.</summary>
    public string? LoadProblem { get; }

    public AppSettings Current => _current;

    public event Action? Changed;

    /// <returns>Null once saved, otherwise why not. The change applies either way.</returns>
    public string? Update(Action<AppSettings> change)
    {
        var settings = _current.Clone();
        change(settings);
        return Replace(settings);
    }

    /// <returns>Null once saved, otherwise why not. The change applies either way.</returns>
    public string? Replace(AppSettings settings)
    {
        _current = settings;
        string? problem = null;
        try { _store.Save(settings); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            problem = $"The settings could not be saved to \"{_store.FilePath}\": {ex.Message}";
        }
        Changed?.Invoke();
        return problem;
    }
}
