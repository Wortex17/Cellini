# Widget index

Quick index of the GUI building blocks: what exists, where it lives and what it is built on. Read before adding a widget, to reuse what is there.

- View models live in `Cellini.GUILib` and reference no UI framework, so other clients (CLI, web) can reuse them.
- Avalonia widgets live in `Cellini.AvaloniaUI`: generic controls in `Controls/`, app widgets in `Widgets/`, shared styles in `App.axaml`.
- How the browser widget behaves is described in [FacetBrowserWidget.md](FacetBrowserWidget.md). The look follows FinPress, see `.claude/CLAUDE.md`.
- To look at a widget, render it with the `cellini-snapshot` skill (`tools/Cellini.Snapshot` in the workspace repo); it can also hover, click and drag.

## Generic base widgets

Reusable as they are, or as base for specialised widgets. Prefer extending these over building alike widgets.

| Widget | View model (`Cellini.GUILib`) | Avalonia (`Cellini.AvaloniaUI`) | What it does |
|---|---|---|---|
| Data grid | `Widgets.DataGrids.DataGridViewModel<TRow>` (abstract), `DataGridColumnViewModel<TRow>` | `Controls.DataGridWidget` (subclass of Avalonia's `DataGrid`) | Rows in columns; resizing, showing and hiding columns, sorting by header click (`IsSortingByHeaderEnabled`). Keeps widths, visibility and sort order in user preferences, resets when they are cleared. |
| Choice menu | `Widgets.ChoiceMenu.ChoiceMenuViewModel`, `ChoiceMenuOptionViewModel` | `Widgets.ChoiceMenuButton` | Soft icon button showing the selected option's icon; opens a menu of all options, the selected one checked. |
| Node icon | (properties, no view model) | `Controls.NodeIcon` | Folder or file glyph with plain badges side by side in the lower right corner: hidden (crossed-out eye outline), then link (arrow) in the corner. Fits any size. Badge size: `BadgeMaxRelativeSize` of the icon width (default 25%), within `BadgeMinSize`/`BadgeMaxSize` (7.5 to 24px) and at least `BadgeMinRelativeSize`; the absolute minimum wins on small icons. Sizes refer to the drawn glyph. |
| Error page | `Widgets.FolderContent.ErrorPageViewModel` | `Widgets.ErrorPageWidget` | Web browser style error page (404, 403, …) with Retry and Go up. Currently tied to `IFacetBrowser`. |

### Data grid

- Concrete grids subclass `DataGridViewModel<TRow>` and pass their columns, the preferences scope and the default sort column. Example: `FolderContentGridViewModel`.
- Columns: stable `Id` (preference key), `Header`, `ValuePath` (row property shown as text), `Alignment`, `DefaultWidth`, `MinWidth`, `IsVisibleByDefault`, `Comparison` (ascending; descending reverses it, so break ties in it). No comparison means not sortable.
- Rows are set with `SetRows`, which keeps instances and returns the removed rows. The view model sorts; views show `Rows` in that order and refresh on `RowsSorted`.
- `DataGridWidget` builds its columns from the column models. Cells show `ValuePath` as text trimmed with an ellipsis; override `CreateCellContent` for more, eg. icons. Example: `FolderContentDataGrid` (icon in the name column, toned-down detail columns, faded hidden rows).
- Preferences, under the grid's scope: `columns.{id}.width`, `columns.{id}.isVisible`, `sort`. Only user changes are stored. Scopes come from a `UserPreferencesContext`, see below.
- The horizontal scroll bar belongs to the whole grid. Columns keep their widths and cut off content with an ellipsis.
- Not there yet: UI to show or hide columns (eg. a header context menu), column reordering, multi-column sort.

## Widgets of the browser

Built for the facet browser; see [FacetBrowserWidget.md](FacetBrowserWidget.md) for behaviour.

| Widget | View model | Avalonia | Built on |
|---|---|---|---|
| Whole browser | `Widgets.FacetBrowserWidgetViewModel` | `Widgets.FacetBrowserWidget` | the panes below |
| Address bar | `Widgets.AddressBar.AddressBarViewModel` | `Widgets.AddressBarWidget` | soft buttons |
| Folder tree | `Widgets.FolderTree.FolderTreeViewModel` | `Widgets.FolderTreeWidget` | Avalonia `TreeView`, node icon |
| Folder content | `Widgets.FolderContent.FolderContentViewModel` | `Widgets.FolderContentWidget` | data grid (details), Avalonia `ListBox` with node icons (icons), error page |
| Details grid | `Widgets.FolderContent.FolderContentGridViewModel` | `Widgets.FolderContentDataGrid` | data grid, node icon |
| Status bar | `Widgets.StatusBar.StatusBarViewModel` | `Widgets.StatusBarWidget` | choice menu (theme), soft buttons |

## Non-visual building blocks

| Part | Where | Purpose |
|---|---|---|
| User preferences | `GUILib.Preferences.IUserPreferences`, `UserPreferences` | Key-value store of GUI settings, saved as JSON. See [FacetBrowserWidget.md](FacetBrowserWidget.md#user-preferences). |
| Preference scopes | `GUILib.Preferences.UserPreferencesScope` | The keys of one owner under a prefix; `Clear` only clears those. |
| Preference contexts | `GUILib.Preferences.UserPreferencesContext` | Stub: where layouts apply. Only `Default` for now; later eg. per paradigm or location. Creates scopes under `context.{Id}.{owner}.`. |
| Appearance | `GUILib.Appearance.AppearanceSettings`, `ThemeMode` | App-wide theme mode, applied by `App.FollowAppearance`. |
| UI dispatcher | `GUILib.Threading.IUIDispatcher`, `AvaloniaUI.Threading.AvaloniaUIDispatcher` | Marshals store events to the UI thread. |
| Collection sync | `GUILib.Collections.ObservableCollectionExtensions.SyncTo` | Minimal moves, inserts and removes, keeps instances and selection. |
| Natural sorting | `GUILib.Text.NaturalStringComparer` | Explorer-like name order, `file2` before `file10`. |
| Icon names | `AvaloniaUI.Converters.MaterialIconKindConverter` | Maps icon names from view models (eg. `WeatherNight`) to Material icons. |

## Shared styles (`App.axaml`)

| Selector | Use |
|---|---|
| `Button.soft` | Chrome-less icon buttons (FinPress density: `Padding="8,3"`, 14px icons). Disabled ones only fade their icon, no hover. |
| `Border.segmented` with `RadioButton.segment` | Segmented switch, all options side by side. Currently unused. |
| `MaterialIcon.node-icon-badge` (`.link`, `.hidden`) | Badges of `NodeIcon`: plain glyphs without tile or outline, links in the accent colour, hidden in the text colour. |
| `DataGrid.widget-grid` | Set by `DataGridWidget`: Explorer-like density (22px rows, 26px header), no grid lines, no cell outline, chevron sort indicator. |
| `TextBlock.cell`, `TextBlock.secondary` | Text cells of widget grids, and toned-down detail cells. |
| Resources | `FolderIconGeometry`, `FileIconGeometry`, `FolderIconBrush`, `FileIconBrush`; dark theme overrides of the background and input fields. |

## Avalonia quirks we ran into

- `DataGrid` (12.1.2): its view of the rows does not follow moves within an `ObservableCollection`, so `DataGridWidget` refreshes its `DataGridCollectionView` on `RowsSorted`.
- `DataGrid`: header clicks only raise `Sorting` for columns with `CanUserSort` and a `CustomSortComparer`; `DataGridWidget` handles the event so the grid never sorts itself.
- `DataGrid`: the column header template keeps a fixed slot for its own sort arrow even when hidden, so a chevron beside the title has no room. The chevron sits above the title instead.
- `DataGrid`: the theme sets the cells' font size (larger than other controls) and minimum heights itself; style `DataGridCell` and `DataGridRow` directly. `DataGrid.widget-grid` sets the cells to `ControlContentThemeFontSize`, like the tree.
- `x:Name` on a `Flyout` does not generate a field; reach it via its button's `Flyout` property.
- Binding `IsVisible` on an element whose `DataContext` is set on the same element resolves against the new data context; wrap it in a `Panel` that holds the `IsVisible` binding.
- Fluent's dark mode uses a pure black background; it is overridden via `FluentTheme.Palettes` (`RegionColor`) and the `TextControlBackground*` brushes.
