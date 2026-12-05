using AgoyRecorder.Core.Settings;

namespace AgoyRecorder.App.ViewModels;

/// <summary>An entry of a drop-down list: a value and what it is called.</summary>
public sealed record Choice<T>(T Value, string Label)
{
    public override string ToString() => Label;
}

/// <param name="Name">Monitor or webcam name; null for the leftmost monitor.</param>
public sealed record VideoChoice(VideoSourceKind Kind, string? Name, string Label)
{
    public override string ToString() => Label;
}

public sealed record SoundSources(bool Computer, bool Microphone);

public enum NoticeKind { Info, Warning }

/// <summary>A message shown in the main window until dismissed or replaced.</summary>
/// <param name="File">A recording the message is about, which can be shown in its folder.</param>
public sealed record Notice(NoticeKind Kind, string Text, string? File = null)
{
    public bool IsWarning => Kind == NoticeKind.Warning;
    public bool HasFile => File != null;
}

/// <summary>Something important enough to interrupt for.</summary>
/// <param name="Details">Technical detail, for example what FFmpeg printed.</param>
public sealed record Problem(string Title, string Message, string? Details = null);

public static class Choices
{
    public static readonly IReadOnlyList<Choice<TimeSpan?>> StopAfter =
    [
        new(null, "Never"),
        new(TimeSpan.FromMinutes(1), "1 minute"),
        new(TimeSpan.FromMinutes(30), "30 minutes"),
        new(TimeSpan.FromHours(1), "1 hour"),
        new(TimeSpan.FromHours(2), "2 hours")
    ];
}
