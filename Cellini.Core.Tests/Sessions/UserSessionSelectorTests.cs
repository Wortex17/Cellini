using Cellini.Core.Preferences;
using Cellini.Core.Sessions;

namespace Cellini.Core.Tests.Sessions;

public sealed class UserSessionSelectorTests
{
    [Theory]
    [InlineData("music", UserSessionSelectorKind.Named, "music")]
    [InlineData("default", UserSessionSelectorKind.Named, "default")]
    [InlineData(":last", UserSessionSelectorKind.Last, null)]
    [InlineData(":temp", UserSessionSelectorKind.Temporary, null)]
    [InlineData(":temp:music", UserSessionSelectorKind.TemporaryCopy, "music")]
    [InlineData(":temp:last", UserSessionSelectorKind.TemporaryCopyOfLast, null)]
    public void TryParse_ReadsEveryForm_AndWritesItBack(string text, UserSessionSelectorKind kind, string? name)
    {
        Assert.True(UserSessionSelector.TryParse(text, out var selector, out var error), error);
        Assert.Equal((kind, name), (selector.Kind, selector.Name));
        Assert.Equal(text, selector.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData(".hidden")]
    [InlineData(":other")]
    [InlineData(":temp:.temp.123")]
    [InlineData("a/b")]
    [InlineData(" padded")]
    public void TryParse_RejectsInvalidSelectors(string text)
    {
        Assert.False(UserSessionSelector.TryParse(text, out _, out var error));
        Assert.NotEmpty(error);
    }

    [Fact]
    public void LaunchOptions_ReadSessionReadOnlyCleanupAndOverrides()
    {
        var options = PreferenceLaunchOptions.Parse(
        [
            "--session", ":temp:music", "--preferences", "readonly", "--cleanup-temp-sessions=1", "--log-level", "Debug",
            "--Preferences:App:appearance.themeMode=Dark", "--Preferences:Session:music.libraryRoots=[\"D:/Music\"]", "--Preferences:Client:avlgui:browser.showHidden=true",
        ], out var errors);

        Assert.Empty(errors);
        Assert.Equal(":temp:music", options.Session?.ToString());
        Assert.True(options.IsReadOnly);
        Assert.True(options.ShouldCleanUpTemporarySessions);
        Assert.Equal("Dark", options.Overrides.App["appearance.themeMode"]);
        Assert.Equal("[\"D:/Music\"]", options.Overrides.Session["music.libraryRoots"]);
        Assert.Equal("true", options.Overrides.ForClient("avlgui")["browser.showHidden"]);
        Assert.Empty(options.Overrides.ForClient("cli"));
    }

    [Fact]
    public void LaunchOptions_CleanUpByDefault_ExceptReadOnly()
    {
        Assert.True(PreferenceLaunchOptions.Parse([], out _).ShouldCleanUpTemporarySessions);
        Assert.False(PreferenceLaunchOptions.Parse(["--preferences", "readonly"], out _).ShouldCleanUpTemporarySessions);
        Assert.False(PreferenceLaunchOptions.Parse(["--cleanup-temp-sessions=0"], out _).ShouldCleanUpTemporarySessions);
    }

    [Fact]
    public void LaunchOptions_ReportInvalidOptions()
    {
        PreferenceLaunchOptions.Parse(["--session", ".bad", "--preferences", "loud", "--cleanup-temp-sessions=2", "--Preferences:Nowhere:x=1", "--Preferences:App:novalue"], out var errors);

        Assert.Equal(5, errors.Count);
    }
}
