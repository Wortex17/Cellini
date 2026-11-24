# Command line

Options of the Cellini desktop app (`Cellini.AvaloniaUI`). Unknown options are ignored.

```
Cellini.AvaloniaUI [--window SPEC]... [--ignore-last-window]
```

From the source folder, put the options after `--`:

```powershell
dotnet run --project Cellini.AvaloniaUI -- --window 1200x800+100+50
```

## Window size and position

Cellini remembers where its window was: the last window you moved, resized, maximized or restored is stored, and the next start opens there.
If that place is no longer reachable, eg. because a monitor was unplugged, the window is moved back onto a screen.

### `--window SPEC`

Opens the window at the given size and position, instead of where it was last.

```
--window [WIDTHxHEIGHT][+X+Y][;screen=SCREEN][;state=normal|maximized]
```

All parts are optional:

| Part | Meaning |
|---|---|
| `WIDTHxHEIGHT` | Size of the window's content, in pixels. Without it, the default size is used. |
| `+X+Y` | Position of the window's top left corner, in pixels. For negative values, the minus comes after the plus, eg. `+-1920+0`. Without it, the window is centered on its screen. |
| `screen=SCREEN` | The screen to open on: its number, starting at 1, or its name. The position then counts from that screen's top left corner. |
| `state=normal` / `state=maximized` | Whether the window opens maximized. |

Sizes and positions are physical pixels, ie. not adjusted for display scaling. Quote the value if it contains `;`, as most shells treat it specially.

Examples:

| Command | Opens the window |
|---|---|
| `--window 1200x800` | 1200 by 800 pixels, centered on the main screen |
| `--window 1200x800+100+50` | 1200 by 800 pixels, 100 pixels from the left and 50 from the top of the desktop |
| `--window "1200x800;screen=2"` | 1200 by 800 pixels, centered on the second screen |
| `--window "+0+0;screen=2;state=maximized"` | maximized on the second screen |
| `--window +-1920+0` | at the default size, on a screen left of the main one |

You can give `--window` several times, once per window. Cellini only opens one window for now and uses the first.

### `--ignore-last-window`

Opens the window at the default size, centered, instead of where it was last.
Use it if the window opens somewhere you cannot reach or use it. Once you move or resize the window, its new place is stored as usual.

## Settings

Window placement and other settings are kept in `%APPDATA%\Cellini\preferences.json` on Windows and `~/.config/Cellini/preferences.json` on Linux.
"Clear user preferences" in the settings menu (cog in the status bar) resets them.
