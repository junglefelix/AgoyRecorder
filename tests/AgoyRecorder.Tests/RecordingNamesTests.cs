using AgoyRecorder.Core.Recording;

namespace AgoyRecorder.Tests;

public class RecordingNamesTests
{
    [Fact]
    public void AutomaticNameCarriesDateAndTime()
    {
        Assert.Equal("Rec_2026-12-05_04-05-06.mkv", RecordingNames.Default(new DateTime(2026, 12, 5, 4, 5, 6)));
    }

    [Theory]
    [InlineData("meeting", "meeting.mkv")]
    [InlineData("meeting.mkv", "meeting.mkv")]
    [InlineData("Meeting.MP4", "Meeting.mkv")]
    [InlineData("  notes v1.2  ", "notes v1.2.mkv")]
    [InlineData("trailing dots...", "trailing dots.mkv")]
    [InlineData("פגישה", "פגישה.mkv")]
    public void TypedNamesBecomeMkvNames(string typed, string expected)
    {
        Assert.True(RecordingNames.TryNormalize(typed, out var name, out _));
        Assert.Equal(expected, name);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(".mkv")]
    [InlineData("a/b")]
    [InlineData(@"..\up")]
    [InlineData("a:b")]
    [InlineData("what?")]
    [InlineData("CON")]
    [InlineData("nul.mkv")]
    [InlineData("com1.backup")]
    public void NamesWindowsCannotUseAreRefusedWithAReason(string typed)
    {
        Assert.False(RecordingNames.TryNormalize(typed, out _, out var error));
        Assert.NotEmpty(error);
    }

    [Fact]
    public void AnExistingFileIsNeverChosen()
    {
        using var folder = new TempFolder();
        folder.Create("talk.mkv");
        folder.Create("talk_2.mkv");

        Assert.Equal(folder.File("talk_3.mkv"), RecordingNames.Unique(folder.Path, "talk.mkv"));
        Assert.Equal(folder.File("new.mkv"), RecordingNames.Unique(folder.Path, "new.mkv"));
    }
}
