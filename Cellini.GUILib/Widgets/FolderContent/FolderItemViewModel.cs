using System.Globalization;
using Cellini.Core.Nodes;
using Cellini.GUILib.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Cellini.GUILib.Widgets.FolderContent;

/// <summary>
/// One entry of the <see cref="FolderContentViewModel"/>. Follows changes of its node.
/// </summary>
public sealed class FolderItemViewModel : ObservableObject, IDisposable
{
    public Node Node { get; }

    public string Name => Node.Attributes.DisplayName;

    /// <summary>
    /// The node's path segment, used for sorting by name, so drives keep their letter order (<c>C:</c> before <c>D:</c>) whatever their labels
    /// </summary>
    public string SortName => Node.Path.LastSegment?.Name ?? Name;

    public bool IsContainer => Node.Attributes.IsContainer;

    public bool IsHidden => Node.Attributes.IsHidden;

    /// <summary>
    /// Whether the item is a link to another location, eg. a symbolic link or a junction
    /// </summary>
    public bool IsLink => Node.Attributes.IsLink;

    /// <returns>Hidden items are shown, but faded</returns>
    public double Opacity => IsHidden ? 0.55 : 1.0;

    public DateTimeOffset? ModifiedTime => Node.Attributes.ModifiedTime;

    public long? Size => Node.Attributes.Size;

    public string ModifiedText => Node.Attributes.ModifiedTime?.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) ?? "";

    public string TypeText => Node.Attributes.TypeDescription ?? "";

    public string SizeText => Node.Attributes.Size is { } size ? FormatSize(size) : "";

    public FolderItemViewModel(Node node, IUIDispatcher dispatcher)
    {
        Node = node;
        _dispatcher = dispatcher;
        node.Changed += HandleNodeChanged;
    }

    public void Dispose()
    {
        Node.Changed -= HandleNodeChanged;
    }

    /// <returns>The size in Explorer style, rounded up to whole KB, eg. <c>1 KB</c> for a 10 byte file.</returns>
    public static string FormatSize(long size)
    {
        var kilobytes = (size + 1023) / 1024;
        return string.Create(CultureInfo.CurrentCulture, $"{kilobytes:N0} KB");
    }

    private void HandleNodeChanged(object? sender, NodeChangedEventArgs e)
    {
        // A renamed node changes its path first, and its attributes once its folder is rediscovered
        if (e.Kinds.HasFlag(NodeChangeKinds.Attributes) || e.Kinds.HasFlag(NodeChangeKinds.Path))
            _dispatcher.RunOrPost(() => OnPropertyChanged(string.Empty));
    }

    private readonly IUIDispatcher _dispatcher;
}
