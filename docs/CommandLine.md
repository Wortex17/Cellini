# Command line

Options of the Cellini desktop app (`Cellini.Client.AvlGui`). Unknown options are ignored.

```
Cellini.Client.AvlGui [--session SELECTOR] [--window SPEC]... [--ignore-window-placement] [--preferences readonly] [--cleanup-temp-sessions=0|1]
    [--Preferences:LAYER:KEY=VALUE]... [--log-level LEVEL] [--Logging:KEY=VALUE]... [--dev-min-discovery-time DURATION]
```

From the source folder, put the options after `--`:

```powershell
dotnet run --project Cellini.Client.AvlGui -- --window 1200x800+100+50
```

## Sessions

Every window belongs to a session. When Cellini closes, the session keeps its open windows, and the next start with that session opens them again, where they were and at the folder they showed.
Closing windows one by one only keeps the last one, like in a web browser. Several sessions can be open at once; the settings menu (cog in the status bar) switches the window's session or opens another one.

### `--session NAME|:last|:temp|:temp:NAME|:temp:last`

Opens the given session.

| Value | Opens |
|---|---|
| `NAME` | The session of that name. It is created if it does not exist, and starts with one window. |
| `:last` | The session used last, ie. of the window that had the focus last. `default` if there is none. |
| `:temp` | A new temporary session. Nothing it changes is kept, except app settings like the theme. It is deleted at a later start, once no Cellini process uses it any more. |
| `:temp:NAME` | A new temporary session that starts as a copy of the session `NAME`, eg. to try something on it. |
| `:temp:last` | A new temporary session that starts as a copy of the session used last. |

Without `--session`, Cellini opens the session the app setting `sessions.startWith` names, by default the session used last.
Session names may contain letters, digits, spaces and most punctuation, but not `\ / : * ? " < > |`, must not start with `:` or `.`, and must not end with a dot or space.

A session's windows can only be open in one Cellini process. Starting Cellini again with a session that is open already quits right away, unless it runs with `--preferences readonly`.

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

## Logging

Cellini writes what it does to its standard output, eg. which session it opened and which windows it opened or closed. Errors go to the standard error stream.
On Windows the desktop app is a GUI program: to keep its log, redirect its output, eg. `Cellini.Client.AvlGui.exe > cellini.log`.

The options follow the `Logging` settings of ASP.NET Core. They also work for `Cellini.Client.CLI`, which logs to the standard error stream only and shows only warnings by default.

### `--log-level LEVEL`

Logs messages of this level and above. Defaults to `Information`.

| Level | Logs |
|---|---|
| `Trace` | Everything, eg. every saved setting |
| `Debug` | Also details, eg. every folder that is listed and where windows are placed |
| `Information` | What Cellini does, eg. sessions and windows that open and close |
| `Warning` | Only problems, eg. settings that could not be saved |
| `Error` | Only failures |
| `Critical` | Only crashes |
| `None` | Nothing |

### `--Logging:KEY=VALUE`

Sets a key of the `Logging` settings, like in an ASP.NET Core `appsettings.json`. The value may also follow as next argument.
Most useful is the level of a single category: a namespace or class name, which includes everything below it.

| Option | Logs |
|---|---|
| `--Logging:LogLevel:Cellini.Core.Sessions=Trace` | Everything about sessions in the core, eg. opening, locks and cleanup |
| `--Logging:LogLevel:Cellini.UI.Sessions=Trace` | Everything about the windows of sessions |
| `--Logging:LogLevel:Cellini.Core=Warning` | Only problems of the core, eg. no folder listings |
| `--Logging:LogLevel:Avalonia=Information` | More of Avalonia's own messages. They are kept at `Warning` by default, as Avalonia logs a lot. |
| `--Logging:Console:FormatterOptions:SingleLine=false` | Each message with its category on a line of its own |

Invalid levels are reported as a warning and skipped.

## Development

Options that help developing Cellini. They are available in every build and do nothing unless given.

### `--dev-min-discovery-time DURATION[-DURATION]`

Makes every discovery take at least this long, ie. every listing of a folder, to see how Cellini behaves on a slow or busy disk.
It does not add to the time a discovery takes anyway: a listing that takes longer stays as long as it is.
With a range, each discovery picks a time within it, so some folders load faster than others.

| Option | Every discovery takes at least |
|---|---|
| `--dev-min-discovery-time 1500ms` | 1.5 seconds |
| `--dev-min-discovery-time 2s` | 2 seconds |
| `--dev-min-discovery-time 500ms-3s` | between 0.5 and 3 seconds |

Durations are milliseconds (`ms`, or a plain number) or seconds (`s`). Cellini logs a warning at the start while the option is given.

## Settings

Settings are kept in `%APPDATA%\Cellini` on Windows and `~/.config/Cellini` on Linux:

- `app.json`: app settings, eg. the theme and the session to start with.
- `sessions/<name>/session.json`: settings of a session shared by all clients.
- `sessions/<name>/clients/avlgui/default.json`: settings of the desktop app in a session, eg. its windows with their size, position and folder, and column widths.

Settings files of versions before, ie. `preferences.json` and the `windows/` folders, are no longer read and left as they are.
Every Cellini process follows the files, so eg. a theme changed in one window shows in all processes.

"Clear user preferences" in the settings menu (cog in the status bar) resets the theme and the column layouts of the window's session.

### `--preferences readonly`

Reads the settings but never writes them: changes are kept for this run only. Takes no locks, so the session may also be open in another process, and deletes no temporary sessions.

### `--cleanup-temp-sessions=0|1`

`0` skips deleting the temporary sessions no process uses any more at the start, `1` deletes them also with `--preferences readonly`. By default they are deleted, except with `--preferences readonly`.

### `--Preferences:LAYER:KEY=VALUE`

Overrides a setting for this run, without saving it. `LAYER` is `App`, `Session` or `Client:KIND`, eg. `Client:avlgui` for the desktop app. Values are JSON, except plain text, which may be given without quotes.

| Option | Sets |
|---|---|
| `--Preferences:App:appearance.themeMode=Dark` | The dark theme |
| `--Preferences:App:sessions.startWith=music` | Starts with the session `music` when `--session` is not given |

Changing an overridden setting in the app ends the override and saves the change. Overrides no setting asks for are logged as a warning after the start, eg. a mistyped key.
