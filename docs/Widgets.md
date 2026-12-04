# Widget index

Quick index of the GUI building blocks: what exists, where it lives and what it is built on. Read before adding a widget, to reuse what is there.

- View models live in `Cellini.UI` and reference no UI framework, so other clients (CLI, web) can reuse them.
- Avalonia widgets live in `Cellini.Client.AvlGui`: generic controls in `Controls/`, app widgets in `Widgets/`, shared styles in `App.axaml`.
- The parts of a window (location bar, Navigator, Browser and Inspector pane, status bar) are named in [WindowLayout.md](WindowLayout.md). How the browser widget behaves is described in [FacetBrowserWidget.md](FacetBrowserWidget.md). Avalonia quirks are collected in [AvaloniaQuirks.md](AvaloniaQuirks.md). The look follows FinPress, see `.claude/CLAUDE.md`.
- To look at a widget, render it with the `cellini-snapshot` skill (`tools/Cellini.Snapshot` in the workspace repo); it can also hover, click and drag.

## Generic base widgets

Reusable as they are, or as base for specialised widgets. Prefer extending these over building alike widgets.

| Widget | View model (`Cellini.UI`) | Avalonia (`Cellini.Client.AvlGui`) | What it does |
|---|---|---|---|
| Data grid | `Widgets.DataGrids.DataGridViewModel<TRow>` (abstract), `DataGridColumnViewModel<TRow>` | `Controls.DataGridWidget` (subclass of Avalonia's `DataGrid`) | Rows in columns; resizing, showing and hiding columns, sorting by header click (`IsSortingByHeaderEnabled`). Keeps widths, visibility and sort order in user preferences, resets when they are cleared. |
| Choice menu | `Widgets.ChoiceMenu.ChoiceMenuViewModel`, `ChoiceMenuOptionViewModel` | `Widgets.ChoiceMenuButton` | Soft icon button showing the selected option's icon; opens a menu of all options, the selected one checked. |
| Node icon | (properties, no view model) | `Controls.NodeIcon` | Folder or file glyph with plain badges side by side in the lower right corner: hidden (crossed-out eye outline), then link (arrow) in the corner. Fits any size. Badge size: `BadgeMaxRelativeSize` of the icon width (default 25%), within `BadgeMinSize`/`BadgeMaxSize` (7.5 to 24px) and at least `BadgeMinRelativeSize`; the absolute minimum wins on small icons. Sizes refer to the drawn glyph. |
| Error page | `Widgets.FolderContent.ErrorPageViewModel` | `Widgets.ErrorPageWidget` | Web browser style error page (404, 403, …) with Retry and Go up. Currently tied to `INodeGraphBrowser`. |
| Middle click | (an `ICommand`) | attached property `Controls.MiddleClick.Command` | Runs a command on a middle click, eg. to open something in a new window. Settable from styles and control themes; inside a menu it also closes the menu. Used by the history menus of the location bar. |
| Loading spinner | (a boolean, eg. `IsLoading`) | style class `spinner` on a `MaterialIcon`, in `App.axaml` | Rotating loading icon. Bind `IsVisible` of the icon itself: it only animates while visible. Shown by the folder content and the status bar while loading. |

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

They share one `INodeGraphBrowser`, which pins and materializes the location with `fs`. Each widget pins what it shows with its own expansion: the folder content expands the location, a cnode with `fs` and an fnode with its own Facet, eg. `a.zip:archive:` with `archive`; the folder tree its root and every expanded item with `fs` and `folders-only`, and shows only containers. Collapsing a tree item removes its pin, so the graph discards the children. Entries are read through `EntryNodes` (Core), so files and folders in archives get the same columns as on disk. The tree does not show archives as expandable yet.

| Widget | View model | Avalonia | Built on |
|---|---|---|---|
| Whole browser | `Widgets.FacetBrowserWidgetViewModel` | `Widgets.FacetBrowserWidget` | the widgets below |
| Location bar | `Widgets.LocationBar.LocationBarViewModel`, `BreadcrumbViewModel`, `HistoryMenuItemViewModel` | `Widgets.LocationBarWidget` | soft buttons, `MenuFlyout` history menus with middle click |
| Folder tree | `Widgets.FolderTree.FolderTreeViewModel` | `Widgets.FolderTreeWidget` | Avalonia `TreeView`, node icon |
| Folder content | `Widgets.FolderContent.FolderContentViewModel` | `Widgets.FolderContentWidget` | data grid (details), Avalonia `ListBox` with node icons (icons), error page |
| Details grid | `Widgets.FolderContent.FolderContentGridViewModel` | `Widgets.FolderContentDataGrid` | data grid, node icon |
| Status bar | `Widgets.StatusBar.StatusBarViewModel` | `Widgets.StatusBarWidget` | choice menu (theme), soft buttons, session menu, node action menu (selection) |
| Node action menus | `Widgets.NodeActions.NodeActionsViewModel`, `NodeActionMenuItemViewModel` | `MenuFlyout` with `NodeActionMenuItemTheme` (`App.axaml`), shown by the folder content, the status bar and the location bar | Avalonia `MenuFlyout`, Material icons, assets; the action icon is `NodeActionIconTemplate` |
| Action confirmation | `Widgets.NodeActions.NodeActionConfirmationViewModel`, `NodeActionConfirmationItemViewModel`, `NodeActionRunner`, `INodeActionConfirmationPresenter` | `Widgets.NodeActionConfirmationWindow`, shown by `HostedWindow` | modal `Window`, node icon |

## Non-visual building blocks

| Part | Where | Purpose |
|---|---|---|
| User preferences | `UI.Preferences.IUserPreferences`, `UserPreferences` | Untyped key-value access to GUI settings, for keys only known at runtime. `UserPreferences` adapts a preference store of Core (App or Client layer) and raises its changes on the UI thread; created without a store it stays in memory, eg. for tests and offscreen windows. See [FacetBrowserWidget.md](FacetBrowserWidget.md#user-preferences). |
| Preference scopes | `UI.Preferences.UserPreferencesScope` | The keys of one owner under a prefix; `Clear` only clears those. |
| Preference contexts | `UI.Preferences.UserPreferencesContext` | Stub: where layouts apply. Only `Default` for now; later eg. per paradigm or location. Creates scopes under `context.{Id}.{owner}.`. |
| Session windows of a client | `UI.Sessions` (`SessionWindows`, `SessionWindow`, `IWindowSessionCommands`) | Which windows a `UserSession` of Core keeps, each under `window.<id>.` in the ClientPreferences. Sessions, their locks and selectors are in `Cellini.Core.Sessions`. See [SessionsDesign.md](SessionsDesign.md). |
| Session windows | `Client.AvlGui.Windowing.SessionWindowHost`, `HostedWindow` | Shows the windows of the open sessions: restores, opens, switches and closes them. |
| Session menu | `UI.Widgets.SessionMenu.SessionMenuViewModel`, `SessionMenuItemViewModel` | New window and session lists of the settings menu; shown by `StatusBarWidget`. |
| Window placement | `UI.Windowing` (`WindowPlacement`, `WindowPlacementStore`, `WindowPlacementResolver`, `LaunchOptions`, `WindowLaunchSpec`), `Client.AvlGui.Windowing.WindowPlacementTracker` | Stores each window's size, position, maximized state and screen, and the session's last placement; restores them, kept on the current screens; default and cascaded placements; `--session`, `--window` and `--ignore-window-placement` on the command line. |
| Browser location | `UI.Widgets.BrowserLocationTracker` | Stores a browser's location in the window preferences, so a restored window opens there. Locations that are no `node://` path are ignored, so such windows open at the home folder. |
| Node labels | `UI.Nodes.NodeLabels` | Names to show for nodes and paths: the graph's root name, else the display name of the facet data, the entry data for cnodes, eg. `fs` or `archive`. |
| Entry changes | `UI.Nodes.EntryNodeChangeSubscription` | Follows a node and the fnode that describes it as an entry as one, eg. a cnode and its `fs` or `archive` fnode, as the data changes on the fnode. Used by the folder content, folder items and tree items. |
| Appearance | `UI.Appearance.AppearanceSettings`, `ThemeMode` | App-wide theme mode, applied by `App.FollowAppearance`. |
| UI dispatcher | `UI.Threading.IUIDispatcher`, `Client.AvlGui.Threading.AvaloniaUIDispatcher` | Marshals node graph events to the UI thread. |
| Collection sync | `UI.Collections.ObservableCollectionExtensions.SyncTo` | Minimal moves, inserts and removes, keeps instances and selection. |
| Natural sorting | `UI.Text.NaturalStringComparer` | Explorer-like name order, `file2` before `file10`. |
| Icon names | `Client.AvlGui.Converters.MaterialIconKindConverter` | Maps icon names from view models (eg. `WeatherNight`) to Material icons. |
| Assets | `UI.Assets.AssetViewModel` | An asset of the AssetServer for a view, eg. an application icon: fetched when created, `Data` set on the UI thread once it arrives, at once if ready. Shown by `Application.DataTemplates` in `App.axaml` by the type of its data: an `EncodedImage` as bitmap, a `SymbolicIcon` (eg. a Facet icon) as Material icon. Put it in a `ContentControl` inside a `Viewbox` to size it. |
| Images | `Client.AvlGui.Converters.EncodedImageBitmapConverter` | Turns `EncodedImage`s from view models, eg. application icons, into bitmaps; one per image. |

## Shared styles (`App.axaml`)

| Selector | Use |
|---|---|
| `Button.soft` | Chrome-less icon buttons (FinPress density: `Padding="8,3"`, 14px icons). Disabled ones only fade their icon, no hover. |
| `Border.segmented` with `RadioButton.segment` | Segmented switch, all options side by side. Currently unused. |
| `MaterialIcon.node-icon-badge` (`.link`, `.hidden`) | Badges of `NodeIcon`: plain glyphs without tile or outline, links in the accent colour, hidden in the text colour. |
| `DataGrid.widget-grid` | Set by `DataGridWidget`: Explorer-like density (22px rows, 26px header), no grid lines, no cell outline, chevron sort indicator. |
| `TextBlock.cell`, `TextBlock.secondary` | Text cells of widget grids, and toned-down detail cells. |
| `NodeActionMenuItemTheme` (resource), `TextBlock.default-action` | Entries of node action menus: icon, label, default actions semi-bold. Set as `ItemContainerTheme` on the `MenuFlyout`. |
| `NodeActionLabelTemplate` (resource) | Label of a node action with the target's icon in front of the target's name, eg. "Open with [icon] VLC media player". Used by the menu entries and the status bar's selection button. |
| Resources | `FolderIconGeometry`, `FileIconGeometry`, `FolderIconBrush`, `FileIconBrush`; dark theme overrides of the background and input fields. |

## Tests

Widgets are tested in `Cellini.Client.AvlGui.Tests` on Avalonia's headless platform, with the app's styles and resources:
show a widget with `Headless.Show`, drive it with `window.Click(control)`, `Headless.Click(control, button)` or `window.Press(key, physicalKey)`, then check view model state and layout.
Popups (menus, flyouts) are shown within their window (`OverlayPopups`), so tests find their entries with `FindVisible` on the window and click them like other controls.
Tests that wait for the app, eg. a delayed save or a folder loading, use `Headless.Run(async () => ...)` and `Headless.WaitUntilAsync`.
Nothing is drawn; use the `cellini-snapshot` skill to look at the GUI. View models are tested in `Cellini.UI.Tests`.
Add a test when adding or fixing a widget's behaviour; keep them about behaviour, not the exact visual tree.

Performance on mass data, eg. a folder of 50,000 files, is checked by the perf checks, not by these tests: see [PerfChecks.md](PerfChecks.md).
Add a perf scenario when a widget or paradigm may get slow on large data.

## Avalonia quirks

Known Avalonia surprises and how we handle them are collected in [AvaloniaQuirks.md](AvaloniaQuirks.md).
