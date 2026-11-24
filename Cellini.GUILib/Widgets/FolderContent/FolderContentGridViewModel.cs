using System.ComponentModel;
using Cellini.GUILib.Preferences;
using Cellini.GUILib.Text;
using Cellini.GUILib.Widgets.DataGrids;

namespace Cellini.GUILib.Widgets.FolderContent;

/// <summary>
/// The details view of a folder: name, date modified, type and size columns, sorted like in Explorer.
/// </summary>
/// <remarks>
/// Ascending order puts folders first; descending order reverses everything, folders included.
/// Ties are broken by name, compared naturally, eg. <c>file2</c> before <c>file10</c>.
/// </remarks>
public sealed class FolderContentGridViewModel : DataGridViewModel<FolderItemViewModel>
{
    /// <summary>
    /// Id of the name column, which clients show with an icon
    /// </summary>
    public const string NameColumnId = "name";

    public DataGridColumnViewModel<FolderItemViewModel> NameColumn { get; }

    public DataGridColumnViewModel<FolderItemViewModel> ModifiedColumn { get; }

    public DataGridColumnViewModel<FolderItemViewModel> TypeColumn { get; }

    public DataGridColumnViewModel<FolderItemViewModel> SizeColumn { get; }

    /// <param name="preferences">Where the layout is kept, eg. a scope of a <see cref="UserPreferencesContext"/></param>
    public FolderContentGridViewModel(IUserPreferences preferences)
        : this(CreateColumns(), preferences)
    {
    }

    private FolderContentGridViewModel(DataGridColumnViewModel<FolderItemViewModel>[] columns, IUserPreferences preferences)
        : base(columns, preferences, columns[0], ListSortDirection.Ascending)
    {
        NameColumn = columns[0];
        ModifiedColumn = columns[1];
        TypeColumn = columns[2];
        SizeColumn = columns[3];
    }

    private static DataGridColumnViewModel<FolderItemViewModel>[] CreateColumns() =>
    [
        new(NameColumnId, "Name", defaultWidth: 300)
        {
            ValuePath = nameof(FolderItemViewModel.Name),
            MinWidth = 80,
            Comparison = ContainersFirst((_, _) => 0),
        },
        new("modified", "Date modified", defaultWidth: 140)
        {
            ValuePath = nameof(FolderItemViewModel.ModifiedText),
            MinWidth = 60,
            Comparison = ContainersFirst((first, second) => Nullable.Compare(first.ModifiedTime, second.ModifiedTime)),
        },
        new("type", "Type", defaultWidth: 120)
        {
            ValuePath = nameof(FolderItemViewModel.TypeText),
            MinWidth = 50,
            Comparison = ContainersFirst((first, second) => NaturalStringComparer.Instance.Compare(first.TypeText, second.TypeText)),
        },
        new("size", "Size", defaultWidth: 90)
        {
            ValuePath = nameof(FolderItemViewModel.SizeText),
            Alignment = DataGridColumnAlignment.End,
            MinWidth = 40,
            Comparison = ContainersFirst((first, second) => Nullable.Compare(first.Size, second.Size)),
        },
    ];

    /// <summary>
    /// Folders before files, then by <paramref name="compare"/>, then by name
    /// </summary>
    private static Comparison<FolderItemViewModel> ContainersFirst(Comparison<FolderItemViewModel> compare) => (first, second) =>
    {
        if (first.IsContainer != second.IsContainer)
            return first.IsContainer ? -1 : 1;
        var result = compare(first, second);
        return result != 0 ? result : NaturalStringComparer.Instance.Compare(first.SortName, second.SortName);
    };
}
