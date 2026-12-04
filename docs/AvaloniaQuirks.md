# Avalonia quirks

Surprises in Avalonia (12.2) and its separately released packages that Cellini ran into, with what we did about them.
Check here before working around odd behaviour, and add an entry whenever a new one turns up, including fixes that did not work.

Entry format: **Symptom**, **Cause**, **Fix**, **Where**. Failed attempts stay listed, so they are not tried again.

## Windows

### A window shown maximized keeps its maximized size when restored

- **Symptom**: Cellini starts maximized from its stored placement. Restoring the window leaves it at the maximized size instead of returning to the stored size.
- **Cause**: Setting `WindowState = Maximized` before the window is shown leaves the platform (Windows) without normal bounds; it only records them while the window is shown normally.
- **Failed fix**: Applying the stored `Position`, `Width` and `Height` again on the first switch back to `WindowState.Normal`. Setting the properties to the values they already had changes nothing, so no resize happens.
- **Fix**: Show the window at its normal bounds and maximize it in its `Opened` event. The platform then knows the bounds to restore to.
- **Where**: `Cellini.Client.AvlGui.Windowing.WindowPlacementTracker.Apply`.
- **Second cause**: That fix was verified with a placement written straight into the preferences, so it still failed when maximizing through the window.
  See the next entry: the stored normal bounds were already the maximized size.

### While maximizing, the window reports its new size before its new state

- **Symptom**: After maximizing, closing and starting again, restoring returns to (nearly) the maximized size. The stored placement has the maximized size as normal bounds.
- **Cause**: `Resized` and `PositionChanged` arrive with the maximized bounds while `WindowState` still is `Normal`; `WindowState` changes afterwards.
  Taking the normal bounds on every change therefore takes the maximized ones.
- **Fix**: Take the normal bounds only once the window rested (after the save delay) or when it closes, and only if it is then shown normally.
- **Where**: `WindowPlacementTracker.CaptureNormalBounds`.
- **Verified**: The whole flow, via Win32 from PowerShell with the preferences backed up: start normal, `ShowWindow(SW_MAXIMIZE)`, close, start again (maximized), `ShowWindow(SW_RESTORE)`; the window returns to the first start's bounds.

### Shutting down from `Startup` crashes the app

- **Symptom**: A second start with a session that is open already should quit with exit code 1, but crashes with `InvalidOperationException: Cannot perform requested operation because the Dispatcher shut down` (exit code `0xE0434352`).
- **Cause**: `IClassicDesktopStyleApplicationLifetime.Shutdown` called from the lifetime's `Startup` event stops the dispatcher before the lifetime enters `Dispatcher.MainLoop`, which then throws.
- **Fix**: Post the shutdown to the dispatcher from `Startup`, so it runs inside the main loop.
- **Where**: `App.StartDesktop`.
- **Verified**: On the real desktop, a second start of an open session exits with code 1 and shows no window.

### A window without a placement does not open centered

- **Symptom**: A new session's first window opens near the top left corner of the screen (26,26), not centered.
- **Cause**: `MainWindow` keeps the default `WindowStartupLocation.Manual`, so without a position the platform picks one.
- **Fix**: Windows with nothing stored always get an explicit placement, `WindowPlacementResolver.Default`, centered on the primary screen.
- **Where**: `SessionWindowHost.ShowWindow`.

## DataGrid (`Avalonia.Controls.DataGrid` 12.1.2)

### The grid does not follow moves within its rows collection

- **Symptom**: Reordering the rows `ObservableCollection` (`Move`) leaves the grid in the old order.
- **Cause**: The grid's internal `DataGridCollectionView` does not apply moves of its source.
- **Fix**: Give the grid an own `DataGridCollectionView` and `Refresh` it after the view model re-sorted (`RowsSorted`).
- **Where**: `Cellini.Client.AvlGui.Controls.DataGridWidget`.

### Header clicks only raise `Sorting` for sortable columns

- **Symptom**: Template columns ignore header clicks.
- **Cause**: The grid only treats a column as sortable with `CanUserSort` and a `SortMemberPath` or `CustomSortComparer`.
- **Fix**: Give sortable columns a dummy `CustomSortComparer` and handle `Sorting` (`e.Handled = true`), so the view model sorts and the grid never does.
- **Where**: `Cellini.Client.AvlGui.Controls.DataGridWidget`.

### The column header keeps room for its sort arrow even when hidden

- **Symptom**: A chevron placed beside the header title cuts the title off in narrow columns.
- **Cause**: The header template reserves a fixed-width slot for its own `SortIcon`, also when it is hidden.
- **Fix**: Hide the grid's `SortIcon` and draw the chevron above the title, like Explorer.
- **Where**: `DataGridWidget` header content, `DataGrid.widget-grid` styles in `App.axaml`.

### Cells have their own, larger font size and minimum heights

- **Symptom**: Grid text is larger than in the tree next to it; rows cannot be made dense.
- **Cause**: The grid theme sets `FontSize` and `MinHeight` on `DataGridCell` and `DataGridRow` itself, so they do not inherit from the grid.
- **Fix**: Style `DataGridCell` and `DataGridRow` directly: `FontSize` from `ControlContentThemeFontSize`, `MinHeight` 0.
- **Where**: `DataGrid.widget-grid` styles in `App.axaml`.

## Controls and XAML

### `x:Name` on a `Flyout` does not generate a field

- **Symptom**: Code-behind cannot find a named flyout.
- **Fix**: Reach it via its button's `Flyout` property.

### A `MenuFlyout` ignores an item container theme styled onto its presenter

- **Symptom**: Entries of a bound `MenuFlyout` show their view model's `ToString()` instead of the header set by an `ItemContainerTheme` in a `MenuFlyoutPresenter` style (`FlyoutPresenterClasses`).
- **Cause**: The flyout hands its own `ItemContainerTheme`, `null` if unset, to the presenter, which overrides the style.
- **Fix**: Set `ItemContainerTheme` on the `MenuFlyout` itself, eg. from a keyed `ControlTheme` resource shared by several flyouts.
- **Where**: `Cellini.Client.AvlGui.Widgets.LocationBarWidget` (history menus).

### A menu closes on any button's release, before handlers of the entry run

- **Symptom**: A middle click handler on a bound menu entry finds its command `null` and does nothing.
- **Cause**: The menu handles the release of any button and closes first. Closing detaches the entry, which clears its data context and with it the bound command. Bubbling handlers, also with `handledEventsToo`, run only after that.
- **Failed fix**: Handling `PointerReleased` bubbling with `handledEventsToo`.
- **Fix**: Handle the release in the tunnel phase, which runs before the entry's own handling, then close the menu and run the command.
- **Where**: `Cellini.Client.AvlGui.Controls.MiddleClick`.

### `PathIcon` does not stretch

- **Symptom**: A `PathIcon` without explicit size stays small inside a larger control.
- **Cause**: The theme gives `PathIcon` a fixed default size.
- **Fix**: Set its `Width` and `Height`, eg. to the bounds of its container.
- **Where**: `Cellini.Client.AvlGui.Controls.NodeIcon`.

### Bindings next to a `DataContext` on the same element resolve against the new data context

- **Symptom**: `IsVisible="{Binding HasErrorPage}"` on an element that also sets `DataContext="{Binding ErrorPage}"` fails to compile (AVLN2000).
- **Fix**: Wrap the element in a `Panel` that holds the `IsVisible` binding.

### Material icon glyphs do not fill their box

- **Symptom**: Badges sized to a quarter of an icon look smaller than that.
- **Cause**: Material glyphs cover about 5/6 of their box.
- **Fix**: Size badges by their drawn glyph and enlarge the box accordingly.
- **Where**: `NodeIcon` (`BadgeGlyphFill`).

## Theme

### Fluent's dark mode has a pure black background

- **Fix**: Override `RegionColor` via `FluentTheme.Palettes` and the `TextControlBackground*` brushes in the dark theme dictionary.
- **Where**: `App.axaml`.

## Headless platform (snapshot tool and widget tests)

### Headless frames cannot be resized by Skia

- **Symptom**: `CreateScaledBitmap` on a captured headless frame throws "Invalid source bitmap type".
- **Fix**: Render at the wanted scale with `SetRenderScaling` instead.
- **Where**: `tools/Cellini.Snapshot` in the workspace repo.

### Timers do not fire while a test blocks the UI thread

- **Symptom**: In a headless widget test, a `DispatcherTimer` never ticks, eg. the grid's delayed column width save, although the test runs `Dispatcher.UIThread.RunJobs()` in a loop for seconds.
- **Cause**: `RunJobs` only runs posted jobs. Timers are fired by the headless session's dispatcher loop, which cannot run while the test holds the UI thread.
- **Fix**: Await while waiting (`await Task.Delay`), so the session's loop runs, timers included: `Headless.Run(async () => ...)` with `Headless.WaitUntilAsync`.
- **Where**: `Cellini.Client.AvlGui.Tests/Headless.cs`.

### Popups are separate top levels, out of reach of the test window

- **Symptom**: A widget test opens a context menu (`IsOpen` is `true`), but finds no `MenuItem` among the descendants of the window or the button, and clicks via the window miss it.
- **Cause**: By default the headless platform shows popups in their own top level, not in the window, and they are not in the logical tree of their target either.
- **Fix**: Start the headless app with `OverlayPopups = true`, like the snapshot tool, so popups are drawn within the window's overlay layer.
- **Where**: `Cellini.Client.AvlGui.Tests/Headless.cs`.

### Bitmaps are not decoded in widget tests

- **Symptom**: A `Bitmap` created from a valid 2x1 PNG in a widget test has a size of 1x1; created from invalid bytes, it does not throw.
- **Cause**: The widget tests use headless drawing, which stubs bitmaps instead of decoding them.
- **Fix**: Tests check only what the converter keeps and hands out; decoding is checked with the snapshot tool, which renders with Skia.
- **Where**: `Cellini.Client.AvlGui.Tests/Controls/EncodedImageBitmapConverterTests.cs`.

### Layout rounds sizes to whole pixels

- **Symptom**: A `NodeIcon` badge computed as 14.4 pixels wide is laid out 15 pixels wide.
- **Cause**: `UseLayoutRounding` is on by default and snaps bounds to device pixels.
- **Fix**: Tests compare laid-out sizes with a tolerance of one pixel.
- **Where**: `Cellini.Client.AvlGui.Tests/Controls/NodeIconTests.cs`.
