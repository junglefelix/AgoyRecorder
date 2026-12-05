namespace AgoyRecorder.Core.Recording;

/// <summary>The loudest sample of each source since the previous reading, 0 to 1.</summary>
public readonly record struct AudioLevels(float Computer, float Microphone);

/// <summary>One recording, from start to finished file.</summary>
interface IRecordingSession : IDisposable
{
    /// <summary>The recording ended on its own. The argument says why.</summary>
    event Action<string>? Failed;

    /// <summary>Something went wrong, but recording continues.</summary>
    event Action<string>? Warning;

    /// <summary>Returns once recording is under way; throws if it cannot be started.</summary>
    /// <returns>How much has already been recorded by then.</returns>
    TimeSpan Start();

    /// <param name="urgent">The computer is about to sleep: finish the file as fast as possible.</param>
    void Stop(bool urgent);

    AudioLevels TakeLevels();

    /// <summary>How long there has been nothing to hear.</summary>
    TimeSpan QuietFor { get; }

    /// <summary>Starts counting the quiet afresh.</summary>
    void ResetQuiet();

    /// <summary>One line of technical detail, for logs.</summary>
    string Describe();
}
