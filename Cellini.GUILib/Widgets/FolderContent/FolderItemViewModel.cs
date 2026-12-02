using System.Globalization;
using Cellini.Core.Graph;
using Cellini.Core.Graph.FileSystem;
using Cellini.GUILib.Nodes;
using Cellini.GUILib.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Cellini.GUILib.Widgets.FolderContent;

/// <summary>
/// One entry of the <see cref="FolderContentViewModel"/>: a child cnode, shown by its entry data, eg. <c>fs</c> or <c>archive</c>. Follows changes of the cnode and its data.
/// </summary>
public sealed class FolderItemViewModel : ObservableObject, IDisposable
{
    public ICNode Node { get; }

    public string Name => NodeLabels.GetDataDisplayName(Node);

    /// <summary>
    /// The node's name, used for sorting by name, so drives keep their letter order (<c>C:</c> before <c>D:</c>) whatever their labels
    /// </summary>
    public string SortName => Node.Name;

    public bool IsContainer => EntryNodes.IsContainer(Node);

    public bool IsHidden => EntryData?.IsHidden ?? false;

    /// <summary>
    /// Whether the item is a link to another location, eg. a symbolic link or a junction
    /// </summary>
    public bool IsLink => EntryData?.IsLink ?? false;

    /// <returns>Hidden items are shown, but faded</returns>
    public double Opacity => IsHidden ? 0.55 : 1.0;

    public DateTimeOffset? ModifiedTime => EntryData?.ModifiedTime;

    public long? Size => EntryData?.Size;

    public string ModifiedText => ModifiedTime?.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) ?? "";

    public string TypeText => EntryData?.TypeDescription ?? "";

    public string SizeText => Size is { } size ? FormatSize(size) : "";

    public FolderItemViewModel(ICNode node, IUIDispatcher dispatcher)
    {
        Node = node;
        _dispatcher = dispatcher;
        _changes = new EntryNodeChangeSubscription(node, HandleNodeChanged);
    }

    public void Dispose()
    {
        _changes.Dispose();
    }

    /// <returns>The size in Explorer style, rounded up to whole KB, eg. <c>1 KB</c> for a 10 byte file.</returns>
    public static string FormatSize(long size)
    {
        var kilobytes = (size + 1023) / 1024;
        return string.Create(CultureInfo.CurrentCulture, $"{kilobytes:N0} KB");
    }

    private IEntryFacetData? EntryData => EntryNodes.GetEntryData(Node);

    private void HandleNodeChanged(NodeChangeKinds kinds)
    {
        // A renamed node changes its path first, and its data once it is rematerialized
        if ((kinds & (NodeChangeKinds.Data | NodeChangeKinds.FNodes | NodeChangeKinds.Path)) != 0)
            _dispatcher.RunOrPost(() => OnPropertyChanged(string.Empty));
    }

    private readonly IUIDispatcher _dispatcher;
    private readonly EntryNodeChangeSubscription _changes;
}
