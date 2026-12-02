using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Material.Icons;
using Material.Icons.Avalonia;

namespace Cellini.Client.AvlGui.Controls;

/// <summary>
/// The icon of a node: a folder or file glyph, with small badges side by side in its lower right corner:
/// hidden items (crossed-out eye), then links (arrow) in the corner itself. Fits any size, eg. 16px in lists and 48px in icon grids.
/// </summary>
/// <remarks>
/// Badges are as large as <see cref="BadgeMaxRelativeSize"/> of the icon's width allows, kept within the absolute
/// <see cref="BadgeMinSize"/> and <see cref="BadgeMaxSize"/> and at least <see cref="BadgeMinRelativeSize"/> of the width.
/// The absolute minimum wins over the relative maximum, so badges stay readable on small icons.
/// All sizes refer to the drawn badge glyph; its box is a bit larger, as Material glyphs only fill about 5/6 of it.
/// <para/>
/// Uses the <c>FolderIconGeometry</c>, <c>FileIconGeometry</c>, <c>FolderIconBrush</c> and <c>FileIconBrush</c> resources of <c>App.axaml</c>.
/// Badges are plain glyphs, coloured by the <c>MaterialIcon.node-icon-badge</c> styles there.
/// </remarks>
public sealed class NodeIcon : UserControl
{
    public static readonly StyledProperty<bool> IsContainerProperty = AvaloniaProperty.Register<NodeIcon, bool>(nameof(IsContainer));

    public static readonly StyledProperty<bool> IsHiddenProperty = AvaloniaProperty.Register<NodeIcon, bool>(nameof(IsHidden));

    public static readonly StyledProperty<bool> IsLinkProperty = AvaloniaProperty.Register<NodeIcon, bool>(nameof(IsLink));

    public static readonly StyledProperty<double> BadgeMinSizeProperty = AvaloniaProperty.Register<NodeIcon, double>(nameof(BadgeMinSize), 7.5);

    public static readonly StyledProperty<double> BadgeMaxSizeProperty = AvaloniaProperty.Register<NodeIcon, double>(nameof(BadgeMaxSize), 24);

    public static readonly StyledProperty<double> BadgeMinRelativeSizeProperty = AvaloniaProperty.Register<NodeIcon, double>(nameof(BadgeMinRelativeSize), 0);

    public static readonly StyledProperty<double> BadgeMaxRelativeSizeProperty = AvaloniaProperty.Register<NodeIcon, double>(nameof(BadgeMaxRelativeSize), 0.25);

    /// <summary>
    /// Shows a folder instead of a file
    /// </summary>
    public bool IsContainer
    {
        get => GetValue(IsContainerProperty);
        set => SetValue(IsContainerProperty, value);
    }

    public bool IsHidden
    {
        get => GetValue(IsHiddenProperty);
        set => SetValue(IsHiddenProperty, value);
    }

    public bool IsLink
    {
        get => GetValue(IsLinkProperty);
        set => SetValue(IsLinkProperty, value);
    }

    /// <summary>
    /// Smallest badge width in pixels. Default 7.5, readable on 16px icons.
    /// </summary>
    public double BadgeMinSize
    {
        get => GetValue(BadgeMinSizeProperty);
        set => SetValue(BadgeMinSizeProperty, value);
    }

    /// <summary>
    /// Largest badge width in pixels. Default 24.
    /// </summary>
    public double BadgeMaxSize
    {
        get => GetValue(BadgeMaxSizeProperty);
        set => SetValue(BadgeMaxSizeProperty, value);
    }

    /// <summary>
    /// Smallest badge width as a fraction of the icon's width. Default 0.
    /// </summary>
    public double BadgeMinRelativeSize
    {
        get => GetValue(BadgeMinRelativeSizeProperty);
        set => SetValue(BadgeMinRelativeSizeProperty, value);
    }

    /// <summary>
    /// Largest badge width as a fraction of the icon's width. Default 0.25, so both badges together cover at most half of the icon.
    /// </summary>
    public double BadgeMaxRelativeSize
    {
        get => GetValue(BadgeMaxRelativeSizeProperty);
        set => SetValue(BadgeMaxRelativeSizeProperty, value);
    }

    public NodeIcon()
    {
        _glyph = new PathIcon();
        _linkBadge = CreateBadge(MaterialIconKind.ArrowTopRight, "link", "Link");
        _hiddenBadge = CreateBadge(MaterialIconKind.EyeOffOutline, "hidden", "Hidden");

        // Side by side in the lower right corner, the link outermost; hidden badges collapse, so the others move into the corner
        var badges = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Children = { _hiddenBadge, _linkBadge },
        };
        Content = new Panel { Children = { _glyph, badges } };
        UpdateGlyph();
        UpdateBadges();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsContainerProperty)
            UpdateGlyph();
        else if (change.Property == IsHiddenProperty || change.Property == IsLinkProperty)
            UpdateBadges();
        else if (change.Property == BoundsProperty
                 || change.Property == BadgeMinSizeProperty || change.Property == BadgeMaxSizeProperty
                 || change.Property == BadgeMinRelativeSizeProperty || change.Property == BadgeMaxRelativeSizeProperty)
            UpdateSizes();
    }

    /// <returns>The badge width for an icon <paramref name="iconWidth"/> wide, see the remarks of <see cref="NodeIcon"/></returns>
    public double GetBadgeSize(double iconWidth)
    {
        var size = iconWidth * BadgeMaxRelativeSize;
        size = Math.Max(size, iconWidth * BadgeMinRelativeSize);
        size = Math.Min(size, BadgeMaxSize);
        return Math.Max(size, BadgeMinSize);
    }

    protected override void OnAttachedToLogicalTree(Avalonia.LogicalTree.LogicalTreeAttachmentEventArgs e)
    {
        base.OnAttachedToLogicalTree(e);
        // Resources are only found once attached
        UpdateGlyph();
    }

    /// <summary>
    /// A plain glyph, no tile or outline, coloured by the <c>MaterialIcon.node-icon-badge</c> styles
    /// </summary>
    private static MaterialIcon CreateBadge(MaterialIconKind kind, string kindClass, string toolTip)
    {
        var badge = new MaterialIcon
        {
            Kind = kind,
        };
        badge.Classes.Add("node-icon-badge");
        badge.Classes.Add(kindClass);
        ToolTip.SetTip(badge, toolTip);
        return badge;
    }

    private void UpdateGlyph()
    {
        _glyph.Data = this.FindResource(IsContainer ? "FolderIconGeometry" : "FileIconGeometry") as Geometry;
        _glyph.Foreground = this.FindResource(IsContainer ? "FolderIconBrush" : "FileIconBrush") as IBrush;
    }

    /// <summary>
    /// Part of a Material icon's box its glyph covers, measured for the badge glyphs
    /// </summary>
    private const double BadgeGlyphFill = 5.0 / 6;

    private void UpdateSizes()
    {
        // The theme gives PathIcons a fixed default size, so the glyph does not stretch on its own
        _glyph.Width = Bounds.Width;
        _glyph.Height = Bounds.Height;

        var size = GetBadgeSize(Bounds.Width) / BadgeGlyphFill;
        foreach (var badge in new[] { _linkBadge, _hiddenBadge })
        {
            badge.Width = size;
            badge.Height = size;
        }
    }

    private void UpdateBadges()
    {
        _linkBadge.IsVisible = IsLink;
        _hiddenBadge.IsVisible = IsHidden;
    }

    private readonly PathIcon _glyph;
    private readonly MaterialIcon _linkBadge;
    private readonly MaterialIcon _hiddenBadge;
}
