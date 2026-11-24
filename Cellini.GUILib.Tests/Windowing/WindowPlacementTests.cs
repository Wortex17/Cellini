using Cellini.GUILib.Preferences;
using Cellini.GUILib.Windowing;

namespace Cellini.GUILib.Tests.Windowing;

public class WindowPlacementTests
{
    [Theory]
    [InlineData("1200x800+100+50", 1200, 800, 100, 50, null, null)]
    [InlineData("1200x800", 1200, 800, null, null, null, null)]
    [InlineData("+-1920+0", null, null, -1920, 0, null, null)]
    [InlineData("1200x800;screen=2;state=maximized", 1200, 800, null, null, "2", true)]
    [InlineData("state=normal;screen=DELL U2720Q", null, null, null, null, "DELL U2720Q", false)]
    public void TryParse_ReadsGeometryAndAttributes(string text, int? width, int? height, int? x, int? y, string? screen, bool? isMaximized)
    {
        Assert.True(WindowLaunchSpec.TryParse(text, out var spec, out _));
        Assert.Equal(new WindowLaunchSpec(width, height, x, y, screen, isMaximized), spec);
    }

    [Theory]
    [InlineData("1200x")]
    [InlineData("0x800")]
    [InlineData("state=minimized")]
    [InlineData("screen=2;1200x800")]
    [InlineData("color=red")]
    public void TryParse_RejectsInvalidSpecs(string text)
    {
        Assert.False(WindowLaunchSpec.TryParse(text, out _, out var error));
        Assert.NotEmpty(error);
    }

    [Fact]
    public void Parse_CollectsWindowsAndSkipsUnknownArguments()
    {
        var options = LaunchOptions.Parse(["--some-framework-option", "--window", "800x600", "--ignore-window-placement", "--session", ":temp", "--window", "bad", "--window", "+0+0"], out var errors);

        Assert.Equal(2, options.Windows.Count);
        Assert.True(options.IgnoresWindowPlacement);
        Assert.Equal(Cellini.GUILib.Sessions.SessionSelector.Temporary, options.Session);
        Assert.Single(errors);
    }

    [Fact]
    public void FitToScreens_KeepsReachableWindow()
    {
        var placement = new WindowPlacement(new ScreenArea(-200, 100, 1000, 700), false, "Primary", null);

        Assert.Equal(placement, WindowPlacementResolver.FitToScreens(placement, TwoScreens));
    }

    [Fact]
    public void FitToScreens_MovesWindowOffScreensOntoItsStoredScreen()
    {
        // Stored on the left screen, now far below it, eg. after a resolution change
        var placement = new WindowPlacement(new ScreenArea(-1500, 3000, 800, 600), false, "Left", new ScreenArea(-1920, 0, 1920, 1080));

        var fitted = WindowPlacementResolver.FitToScreens(placement, TwoScreens);

        Assert.Equal(new ScreenArea(-1500, 1040 - 600, 800, 600), fitted.Bounds);
        Assert.Equal("Left", fitted.ScreenName);
    }

    [Fact]
    public void FitToScreens_MovesWindowOfRemovedScreenOntoPrimaryAndShrinksIt()
    {
        var placement = new WindowPlacement(new ScreenArea(4000, 100, 3000, 1500), true, "Removed", new ScreenArea(3840, 0, 3840, 2160));

        var fitted = WindowPlacementResolver.FitToScreens(placement, TwoScreens);

        Assert.Equal(new ScreenArea(0, 0, 2560, 1400), fitted.Bounds);
        Assert.Equal("Primary", fitted.ScreenName);
        Assert.True(fitted.IsMaximized);
    }

    [Fact]
    public void FromSpec_PlacesRelativeToChosenScreenOrCentered()
    {
        var relative = WindowPlacementResolver.FromSpec(ParseSpec("100x100+10+20;screen=2"), TwoScreens, (1100, 680));
        Assert.Equal(new ScreenArea(-1920 + 10, 20, 100, 100), relative.Bounds);

        var centered = WindowPlacementResolver.FromSpec(ParseSpec("state=maximized"), TwoScreens, (1000, 600));
        // Default size scaled by the primary screen's 150%
        Assert.Equal(new ScreenArea((2560 - 1500) / 2, (1400 - 900) / 2, 1500, 900), centered.Bounds);
        Assert.True(centered.IsMaximized);
    }

    [Fact]
    public void Store_RoundTripsLastPlacement()
    {
        var preferences = new UserPreferences();
        var placement = new WindowPlacement(new ScreenArea(-100, 20, 800, 600), true, "Left", new ScreenArea(-1920, 0, 1920, 1080));

        var sessionPreferences = new UserPreferences();
        new WindowPlacementStore(preferences, sessionPreferences).Save(placement);

        Assert.True(new WindowPlacementStore(preferences, sessionPreferences).TryGetWindowPlacement(out var restored));
        Assert.Equal(placement, restored);
        Assert.True(new WindowPlacementStore(new UserPreferences(), sessionPreferences).TryGetLastPlacement(out var last));
        Assert.Equal(placement, last);
    }

    [Fact]
    public void Default_CentersOnPrimaryScreen()
    {
        var placement = WindowPlacementResolver.Default(TwoScreens, (1000, 600));

        Assert.Equal(new ScreenArea((2560 - 1500) / 2, (1400 - 900) / 2, 1500, 900), placement.Bounds);
        Assert.False(placement.IsMaximized);
    }

    [Fact]
    public void Cascade_OffsetsByScaledStepsAndStaysOnTheWorkingArea()
    {
        var placement = new WindowPlacement(new ScreenArea(100, 100, 1500, 900), true, "Primary", TwoScreens[0].Bounds);

        var cascaded = WindowPlacementResolver.Cascade(placement, 2, TwoScreens);
        // 32 logical pixels at 150%, twice
        Assert.Equal(new ScreenArea(196, 196, 1500, 900), cascaded.Bounds);
        Assert.True(cascaded.IsMaximized);

        var atCorner = WindowPlacementResolver.Cascade(placement with { Bounds = new ScreenArea(1100, 480, 1500, 900) }, 1, TwoScreens);
        Assert.Equal(new ScreenArea(2560 - 1500, 1400 - 900, 1500, 900), atCorner.Bounds);
    }

    private static WindowLaunchSpec ParseSpec(string text)
    {
        Assert.True(WindowLaunchSpec.TryParse(text, out var spec, out _));
        return spec;
    }

    private static readonly IReadOnlyList<ScreenInfo> TwoScreens =
    [
        new("Primary", new ScreenArea(0, 0, 2560, 1440), new ScreenArea(0, 0, 2560, 1400), 1.5, IsPrimary: true),
        new("Left", new ScreenArea(-1920, 0, 1920, 1080), new ScreenArea(-1920, 0, 1920, 1040), 1.0, IsPrimary: false),
    ];
}
