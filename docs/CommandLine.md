# Command line

Options of the Cellini desktop app (`Cellini.AvaloniaUI`). Unknown options are ignored.

```
Cellini.AvaloniaUI [--session NAME|:last|:temp] [--window SPEC]... [--ignore-window-placement]
```

From the source folder, put the options after `--`:

```powershell
dotnet run --project Cellini.AvaloniaUI -- --window 1200x800+100+50
```

## Sessions

Every window belongs to a session. When Cellini closes, the session keeps its open windows, and the next start with that session opens them again, where they were and at the folder they showed.
Closing windows one by one only keeps the last one, like in a web browser. Several sessions can be open at once; the settings menu (cog in the status bar) switches the window's session or opens another one.

### `--session NAME|:last|:temp`

Opens the given session.

| Value | Opens |
|---|---|
| `NAME` | The session of that name. It is created if it does not exist, and starts with one window. |
| `:last` | The session used last, ie. of the window that had the focus last. `default` if there is none. |
| `:temp` | A new temporary session. It is deleted once its windows closed, so nothing it changes is kept, except app settings like the theme. |

Without `--session`, Cellini opens the session used last.
Session names may contain letters, digits, spaces and most punctuation, but not `\ / : * ? " < > |`, must not start with `:` or `~`, and must not end with a dot or space.

A session's windows can only be open in one Cellini process. Starting Cellini again with a session that is open already quits right away.

## Window size and position

Cellini remembers where each window was. A new window opens where the window was that you moved or resized last.
If that place is no longer reachable, eg. because a monitor was unplugged, the window is moved back onto a screen.

### `--window SPEC`

Opens a window at the given size and position, instead of the session's windows.
The session forgets the windows it had and keeps the new ones instead. To try something without changing a session, add `--session :temp`.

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

You can give `--window` several times, once per window.

### `--ignore-window-placement`

Opens the session's windows at the default size, centered and cascaded, instead of where they were.
Use it if a window opens somewhere you cannot reach or use it. The windows keep their folders. Once you move or resize a window, its new place is stored as usual.

## Settings

Settings are kept in `%APPDATA%\Cellini` on Windows and `~/.config/Cellini` on Linux:

- `preferences.json`: app settings, eg. the theme.
- `sessions/<name>/session.json`: settings of a session, eg. column widths.
- `sessions/<name>/windows/`: one file per window of the session, eg. its size and position.

"Clear user preferences" in the settings menu (cog in the status bar) resets the app settings and those of the window's session.
