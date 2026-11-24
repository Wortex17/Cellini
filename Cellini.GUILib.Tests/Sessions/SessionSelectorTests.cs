using Cellini.GUILib.Sessions;

namespace Cellini.GUILib.Tests.Sessions;

public class SessionSelectorTests
{
    [Theory]
    [InlineData(":last", SessionSelectorKind.Last, null)]
    [InlineData(":temp", SessionSelectorKind.Temporary, null)]
    [InlineData("default", SessionSelectorKind.Named, "default")]
    [InlineData("Music 2025", SessionSelectorKind.Named, "Music 2025")]
    public void TryParse_ReadsNamesAndSelectors(string text, SessionSelectorKind kind, string? name)
    {
        Assert.True(SessionSelector.TryParse(text, out var selector, out _));
        Assert.Equal(new SessionSelector(kind, name), selector);
        Assert.Equal(text, selector.ToString());
    }

    [Theory]
    [InlineData(":unknown")]
    [InlineData("")]
    [InlineData("~temp-1")]
    [InlineData("a/b")]
    [InlineData("a:b")]
    [InlineData("trailing.")]
    [InlineData("trailing ")]
    [InlineData("NUL")]
    [InlineData("com1.txt")]
    public void TryParse_RejectsInvalidNames(string text)
    {
        Assert.False(SessionSelector.TryParse(text, out _, out var error));
        Assert.NotEmpty(error);
    }

    [Fact]
    public void Named_ThrowsForInvalidName()
    {
        Assert.Throws<ArgumentException>(() => SessionSelector.Named("a|b"));
    }
}
