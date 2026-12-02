using Avalonia;
using Avalonia.Controls;
using Cellini.Client.AvlGui.Controls;
using Material.Icons.Avalonia;

namespace Cellini.Client.AvlGui.Tests.Controls;

public class NodeIconTests
{
    /// <param name="expectedBadgeSize">
    /// Drawn width of one badge: a quarter of the icon, but at least 7.5 and at most 24 pixels.
    /// Layout rounds the badge's box to whole pixels, so the drawn width may be off by up to one pixel.
    /// </param>
    [Theory]
    [InlineData(16, 7.5)]
    [InlineData(48, 12)]
    [InlineData(200, 24)]
    public Task Badges_AreSizedByIconWidth(double iconSize, double expectedBadgeSize) => Headless.Run(() =>
    {
        var icon = new NodeIcon { Width = iconSize, Height = iconSize, IsHidden = true, IsLink = true };
        var window = Headless.Show(new Border { Child = icon });

        foreach (var badge in FindBadges(icon))
        {
            // Material glyphs fill 5/6 of their box
            Assert.InRange(badge.Bounds.Width * 5 / 6, expectedBadgeSize - 1, expectedBadgeSize + 1);
            Assert.Equal(badge.Bounds.Width, badge.Bounds.Height, precision: 3);
        }
        window.Close();
    });

    [Fact]
    public Task Badges_SitInLowerRightCorner_HiddenThenLink() => Headless.Run(() =>
    {
        var icon = new NodeIcon { Width = 48, Height = 48, IsHidden = true, IsLink = true };
        var window = Headless.Show(new Border { Child = icon });

        var badges = FindBadges(icon);
        Assert.Equal(2, badges.Count);
        Assert.Contains("hidden", badges[0].Classes);
        Assert.Contains("link", badges[1].Classes);
        var link = Corners(icon, badges[1]);
        Assert.Equal(icon.Bounds.Width, link.Right, precision: 3);
        Assert.Equal(icon.Bounds.Height, link.Bottom, precision: 3);
        Assert.Equal(link.Left, Corners(icon, badges[0]).Right, precision: 3);
        window.Close();
    });

    [Fact]
    public Task OnlyBadge_MovesIntoCorner() => Headless.Run(() =>
    {
        var icon = new NodeIcon { Width = 48, Height = 48, IsHidden = true };
        var window = Headless.Show(new Border { Child = icon });

        var badge = Assert.Single(FindBadges(icon));
        Assert.Contains("hidden", badge.Classes);
        Assert.Equal(icon.Bounds.Width, Corners(icon, badge).Right, precision: 3);
        window.Close();
    });

    private static List<MaterialIcon> FindBadges(NodeIcon icon)
        => icon.FindVisible<MaterialIcon>().Where(badge => badge.Classes.Contains("node-icon-badge")).ToList();

    /// <returns>The bounds of <paramref name="badge"/> relative to <paramref name="icon"/></returns>
    private static (double Left, double Right, double Bottom) Corners(NodeIcon icon, Control badge)
    {
        var topLeft = badge.TranslatePoint(default, icon)!.Value;
        return (topLeft.X, topLeft.X + badge.Bounds.Width, topLeft.Y + badge.Bounds.Height);
    }
}
