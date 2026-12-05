using System.Windows.Input;
using AgoyRecorder.App.Services;
using AgoyRecorder.Core.Settings;

namespace AgoyRecorder.Tests;

public class ShortcutTests
{
    [Theory]
    [InlineData("Ctrl+Alt+R")]
    [InlineData("Ctrl+Shift+5")]
    [InlineData("Alt+PageUp")]
    [InlineData("F9")]
    [InlineData("Ctrl+Alt+Shift+Win+OemPlus")]
    public void AShortcutReadsBackAsWritten(string written)
    {
        Assert.Equal(written, Shortcut.Parse(written)?.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("R")]               // typing an R must not start a recording
    [InlineData("Shift+R")]
    [InlineData("Ctrl")]
    [InlineData("Ctrl+")]
    [InlineData("Hyper+R")]
    [InlineData("Ctrl+65")]
    [InlineData("Ctrl+LeftAlt")]
    public void WhatCannotBeAShortcutIsRefused(string written)
    {
        Assert.Null(Shortcut.Parse(written));
    }

    [Fact]
    public void CaseAndSpacesDoNotMatter()
    {
        Assert.Equal(new Shortcut(ModifierKeys.Control | ModifierKeys.Alt, Key.R), Shortcut.Parse(" alt + CTRL + r "));
    }

    [Fact]
    public void TwoDifferentShortcutsStartAndStop()
    {
        Assert.Equal([ShortcutAction.Start, ShortcutAction.Stop], Shortcut.Wanted(new AppSettings()).Select(w => w.Action));
    }

    [Fact]
    public void TheSameKeysForBothSwitchBetweenThem()
    {
        var wanted = Shortcut.Wanted(new AppSettings { StartShortcut = "F9", StopShortcut = "f9" });

        Assert.Equal(ShortcutAction.Toggle, Assert.Single(wanted).Action);
    }

    [Fact]
    public void AnEmptyShortcutIsLeftOut()
    {
        var wanted = Shortcut.Wanted(new AppSettings { StartShortcut = "" });

        Assert.Equal(ShortcutAction.Stop, Assert.Single(wanted).Action);
    }
}
