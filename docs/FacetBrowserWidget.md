# Facet browser widget

Status: first version, file browser paradigm only.

The facet browser widget is an Explorer-like client for one `IFacetBrowser` (see [FacetBrowserDesign.md](FacetBrowserDesign.md) for the model behind it).
It is made of independent pane widgets, so panes can be reused or recombined later, eg. a tree without a content pane.
All widgets, including the generic ones the panes are built on, are listed in [Widgets.md](Widgets.md).

## Layout

```
+--------------------------------------------------------------+
| <- -> ^  [ This PC > Local Disk (C:) > Users > me ]       ⟳  |  Address bar
+----------------+---------------------------------------------+
| Folder tree    | Folder content                              |
|  > C:          |  Name           Date modified  Type    Size  |
|    > Users     |  Documents      ...            File folder   |
|      > me      |  notes.txt      ...            TXT File 1 KB |
|  > D:          |                                             |
+----------------+---------------------------------------------+
| 12 items  3 selected  Loading…    (o)Details ( )Icons  A  *   |  Status bar
+--------------------------------------------------------------+
```

- Tree and content scroll independently. A splitter between them resizes the tree.
- The window starts at the user's home directory.

### Window placement

- Whichever window was moved, resized, maximized or restored last stores its placement as `windows.last` in the user preferences: position, content size, maximized state and screen (name and bounds). It is saved once the window rests for half a second, and when it closes. Minimizing is not stored.
- On start, the window opens at that placement. If its title bar would be mostly off all screens, eg. after a monitor was removed or a resolution changed, it is moved onto the screen it was stored for, or the primary screen, and shrunk to fit.
- Command line options (`LaunchOptions`): `--window` opens at a given size and position, `--ignore-last-window` at the default. See [CommandLine.md](CommandLine.md).
- Each `--window` describes one window, so the syntax already allows several, and more attributes per window later (eg. a location). Only the first is used for now.
- Placements per window or per layout are not done yet.

## Panes

| Pane | View model (`Cellini.GUILib.Widgets`) | Avalonia widget (`Cellini.AvaloniaUI.Widgets`) |
|---|---|---|
| Whole browser | `FacetBrowserWidgetViewModel` | `FacetBrowserWidget` |
| Address bar | `AddressBar.AddressBarViewModel` | `AddressBarWidget` |
| Folder tree | `FolderTree.FolderTreeViewModel` | `FolderTreeWidget` |
| Folder content | `FolderContent.FolderContentViewModel` | `FolderContentWidget` |
| Error page | `FolderContent.ErrorPageViewModel` | `ErrorPageWidget` |
| Status bar | `StatusBar.StatusBarViewModel` | `StatusBarWidget` |

- View models live in `Cellini.GUILib` and reference no UI framework. Panes only share the `IFacetBrowser` (and the store), not each other, except the status bar, which summarises the folder content.
- Store events may arrive on any thread. View models marshal them via `IUIDispatcher`; the Avalonia client implements it with `Dispatcher.UIThread`.
- `FacetBrowserWidgetViewModel` must be created on the UI thread, so the browser raises its events there.

### Address bar

- Back, forward and up buttons, plus a refresh button at the end. Up counts as a navigation, ie. it can be undone with back.
- They are soft buttons (`Button.soft` in `App.axaml`) with Material icons: no chrome, a background only on hover and press.
  Soft buttons are dense like FinPress's status bar buttons (`Padding="8,3"`, 14px icons); the address bar makes them square and as high as the address field.
  Disabled ones only fade their icon and do not react to hover, so they draw less attention than enabled ones.
- The address shows as breadcrumbs. Each crumb navigates to that ancestor. Crumbs use the display name of known nodes, eg. `Local Disk (C:)` instead of `C:`.
- Clicking empty space in the bar turns it into a text field with the canonical `vfs://` path.
  - Enter navigates. Accepted are `vfs://` paths and absolute native paths (`C:\Users`, `/home/me`).
  - Escape or leaving the field cancels.
  - Invalid input keeps the field open and marks it, with the reason as tool tip.

### Folder tree

- Mirrors the navigation pane of Explorer: shows folders only.
- The store root (`vfs:///`) is not shown. Its children are the top level, ie. the drive letters on Windows and the folders of `/` on Linux. The root is always expanded.
- Folders load their children lazily on expansion. Until then they show a placeholder child, so they are expandable.
- Expanding a folder reports it as `Expanded` to the store, which lists and watches it. Collapsing releases that again.
- The tree highlights the browser's location, expanding the ancestors as needed. A location at the root, a file or an error highlights nothing.
- A single click on a folder navigates there.
- No horizontal scrolling. Long names are trimmed and show in full as tool tip.

### Folder content

- Details view: a data grid (`FolderContentGridViewModel`, `FolderContentDataGrid`) with name, date modified, type and size columns. Icons view: wrapping grid of large icons. Switched from the status bar.
- The details grid decides the order of the items in both views. Clicking a column header sorts by it, ascending first, then toggling.
  - Ascending puts folders first; descending reverses everything, folders included, like Explorer.
  - Ties are broken by name. Names compare naturally (`file2` before `file10`), by path segment, so drives stay in letter order.
  - The sorted column shows a chevron above its title.
- Columns have a default width the user can change by dragging their edge, down to a minimum width set by the app. Content too wide is cut off with an ellipsis. If the columns are wider than the pane, the whole grid scrolls horizontally.
- Column widths, shown or hidden columns and the sort order are kept in the user preferences, in the default context (not per folder). There is no UI to hide columns yet.
- Rows are about as dense as Explorer's in Windows 10: 22px rows, 26px header.
- Hidden items are shown, but faded, and their icon has a crossed-out eye badge in the lower right corner.
- Links (symbolic links, junctions) have an arrow badge in the lower right corner of their icon. A hidden link shows both, the eye left of the arrow. Windows `.lnk` shortcut files are plain files to the VFS and get no badge yet.
- Both badges show in the details and icons views and in the folder tree (`NodeIcon`).
- Double click or Enter enters folders. Opening a file does nothing for now.
- Multiple selection with Ctrl and Shift.
- Shows "Loading…" while the location resolves and has no items yet, and "This folder is empty." for empty folders.

### Error pages

Errors are handled like a web browser does, not like Explorer:

- No dialogs, and the browser never moves somewhere else on its own. The location stays at the requested path and the content pane shows a page in its place.
- The address bar keeps showing the requested path, so it can be corrected.
- Every page offers "Retry" and "Go up".

| Page | When |
|---|---|
| 404 Not found | The path does not resolve, eg. a typo, or the location was deleted while visiting it. |
| 403 Access denied | The folder exists, but listing it is not permitted. |
| 400 Invalid address | The path does not belong to the store, eg. another scheme, or a Facet step that is not available. |
| 503 Unavailable | The location is temporarily not available, eg. a drive without medium. |
| 500 Something went wrong | Any other failure. |
| This is a file | The location is a file; showing file contents is not supported yet. |

The status codes are borrowed from HTTP for recognisability; they are derived from `NodeErrorKind`.

### Status bar

- Item count, selected item count, and "Loading…" while the location's children are being discovered.
- No item count while an error page is shown.
- View mode switch (details, icons) on the right.
- Theme menu: a choice menu (see below) for following the system, light and dark. Stored in the user preferences.
- Settings cog, opening a menu. "Clear user preferences" resets every stored setting to its default at once, eg. the theme back to auto.

### Choice menu

A compact pick of one out of a few options, used for the theme. View model `ChoiceMenu.ChoiceMenuViewModel`, Avalonia widget `ChoiceMenuButton`.

- A soft icon button showing the selected option's icon. Clicking it opens a menu of all options, the selected one checked.
- The tool tip shows the title and the selected option, eg. "Theme: Light".
- Options name their icon (`IconName`); the Avalonia client reads it as a Material icon kind.
- A segmented switch, ie. all options side by side as one button group, is also styled in `App.axaml` (`Border.segmented` with `RadioButton.segment`), but currently unused.

## User preferences

GUI settings are kept in `Preferences.IUserPreferences` (`Cellini.GUILib`), a key-value store shared by all widgets of the app.

- `UserPreferences` keeps them in memory and saves them as JSON on every change: `%APPDATA%\Cellini\preferences.json` on Windows, `~/.config/Cellini/preferences.json` on Linux.
- Keys are dotted and grouped by owner, eg. `appearance.themeMode`. Values are JSON; enums are stored by name. Defaults are not stored.
- Layouts that may differ by where the user is, eg. column widths, live in a context: `UserPreferencesContext` creates a `UserPreferencesScope` under `context.{context}.{owner}.`, eg. `context.default.folderContent.details.columns.name.width`. Only the `default` context exists so far.
- An unreadable file starts with defaults instead of failing.
- Owners follow `Changed`, which also fires with a `null` key when everything is cleared, and fall back to their defaults.
- `Appearance.AppearanceSettings` wraps the app-wide look (theme mode). The client applies it; the Avalonia `App` maps it to `RequestedThemeVariant`.
- Only the GUI uses them, not `Cellini.Core`.

## Not done yet

- Opening files, context menus, drag and drop, renaming and other file operations.
- Hiding columns from the UI, reordering columns, sorting per folder.
- Overflowing breadcrumbs for deep paths are clipped instead of collapsed.
- Reporting visible rows as `Seen` to the store.
- System icons; generic folder and file glyphs are used.
- Other paradigms, eg. a music browser.
