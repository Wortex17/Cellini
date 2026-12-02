# Sessions design

Status: draft from design discussion, 2026-11-24. Implemented for the desktop app, see [Implementation status](#implementation-status).

Describes users, sessions and clients (windows, terminals), where their preferences are kept and how windows are restored.
The node model is described separately in `design/NodeGraph.md` of the workspace repository.

## Implementation status

Implemented in `Cellini.UI` and `Cellini.Client.AvlGui` as described below, see [Placement in the code](#placement-in-the-code).

Verified on the real desktop (Windows 10, Win32 and UI Automation from PowerShell, with the settings folder backed up and restored):

- Two `--window` windows closed one by one: the session keeps only the last. A restart restores it at its placement; maximize, close and restart opens it maximized, and restoring returns to its normal bounds.
- After the process is killed with two windows open, both are restored.
- A second start with an open session exits with code 1 and shows no window.
- `:temp` is deleted when its window closes; a killed temporary session is deleted at the next start.
- `--ignore-window-placement` opens the stored windows centered and cascaded.
- "New window" opens a cascaded copy; "Switch session" closes the session, keeps both its windows and opens the other session's stored windows; "Open session" with a new temporary session opens it next to the open one, and closing its window deletes it.

Not verified: shutdown by the OS (log off), Linux, and moving the old keys out of `preferences.json`, which already ran on the user's machine before.

Not implemented yet:

- Terminals: `Session` has terminal client files, but the CLI does not use them, as it is not implemented.
- Creating a named session from the GUI. The GUI switches to existing sessions or a new temporary one; named sessions are created with `--session NAME`.
- Handing a second launch over to the running process; it quits instead.
- The open questions below.

## Goals

- Every window and every terminal belongs to a named session. Closing the app keeps the session's windows; the next start with that session restores them.
- Sessions are independent: starting a new session leaves the windows stored in another one untouched.
- The GUI and the CLI share sessions without dropping each other's state: the CLI never touches a session's windows, the GUI never touches its terminals.
- Every preference lives at exactly one level: app, session or client.
- Several sessions can be open at once in one GUI process, and a window can switch to another session without quitting the app.

## Terms

| Term | Meaning |
|---|---|
| Host user | The operating system account Cellini runs as: its name, home folder and config folder. |
| Cellini user | The user as Cellini sees it. Owns the app preferences and the sessions. For now exactly one per host user. |
| Session | A named set of clients and the preferences they share, eg. `default` or `music`. |
| Session selector | What `--session` takes: a session name, or a special selector starting with `:`, eg. `:last`. |
| Client | Something a user works in, inside a session: a window or a terminal. Has an id that is stable within its session. |
| Window | A GUI window of a desktop client. |
| Terminal | A CLI client, eg. an interactive CLI prompt. |
| Open session | A session with at least one open window in the running GUI process. |
| Preference level | Where a preference lives: app, session or client. |

## Host user and Cellini user

A small layer between the two, so they can drift apart later without touching the rest:

- `HostUser` describes the OS account and gives its config root: `%APPDATA%` on Windows, `~/.config` on Linux.
- `CelliniUser` gives the folder of everything Cellini keeps for the user. For now it is created from the host user and its folder is `<config root>/Cellini`, ie. where `preferences.json` already is.
- Everything else asks the `CelliniUser` for paths, never the host user or `Environment` directly.
- Several Cellini users per host user (like browser profiles for different people) are possible later as subfolders. That is a move of files behind `CelliniUser`, not a change elsewhere.

## Files

```
Cellini/
├── preferences.json              App preferences of the Cellini user
└── sessions/
    ├── default/
    │   ├── session.json          Session preferences and the session's state
    │   ├── windows/
    │   │   └── <window id>.json  Window preferences, eg. placement
    │   └── terminals/
    │       └── <terminal id>.json Terminal preferences, eg. location and history
    ├── music/
    │   └── ...
    └── ~temp-<id>/               A temporary session, see :temp
```

- One file per level and client. A client file is only written by the process that hosts the client.
- `preferences.json` and `session.json` may be written by several processes, eg. the GUI and the CLI. Every save takes an exclusive lock on the file, reads it again, applies only the keys this process changed since it last saved, writes and unlocks. Changes from other processes are only picked up on the next save or start, not live.
- Session names are folder names: valid on Windows and Linux (no `\ / : * ? " < > |`, no trailing dot or space). Names starting with `:` are selectors, names starting with `~` are reserved for Cellini.
- A session folder is created on first use.

## Preference levels

Every preference is declared at one level. Reading and writing it always go to that level's file. There is no general fallback from window to session to app; where a fallback makes sense, it is written out for that preference (see [Window placement](#window-placement)).

| Level | File | Examples |
|---|---|---|
| App | `preferences.json` | Theme, which session to start with |
| Session | `sessions/<name>/session.json` | Fallback window placement (last placement), column layouts per context |
| Window | `sessions/<name>/windows/<id>.json` | Placement, maximized state, location |
| Terminal | `sessions/<name>/terminals/<id>.json` | Location, history |

Preference contexts (`UserPreferencesContext`, eg. per paradigm or location) are a separate axis within a level. Column layouts are session × context.

Moving the existing keys:

| Key | Today | Level |
|---|---|---|
| `appearance.themeMode` | `preferences.json` | App |
| `windows.last` | `preferences.json` | Session |
| `context.<context>.<owner>.*` | `preferences.json` | Session |

On the first start with sessions, session keys found in `preferences.json` move to the `default` session.

## Choosing the session

```
--session NAME | :last | :temp
```

- `NAME` opens that session, and creates it if it does not exist.
- `:last` opens the session that was used last, ie. the one of the window that had the focus last. Temporary sessions never become the last one.
- `:temp` creates a temporary session. It is deleted when its last window closes or the app quits. Temporary sessions left over after a crash are deleted at the next start, unless another process holds them.
- Without `--session`, the app preference `sessions.startWith` decides. It holds a selector: `:last` or a session name, eg. `default`.

## Starting

1. Resolve the selector to a session and open it.
2. With `--window`: drop the session's stored windows and open one window per `--window` instead. They are the session's windows from then on, so the next start restores them, not the ones dropped.
3. Otherwise restore the session's windows from `windows/*.json`. If there are none, open one window at the [fallback placement](#window-placement).

`--window` thus replaces a session's layout. To try something without touching a session, combine it with `:temp`, eg. `--session :temp --window 1200x800`. Dev commands always use `:temp`, so they never change the user's sessions. The snapshot tool keeps its preferences in memory and opens no session at all.

`--ignore-last-window` becomes `--ignore-window-placement`: the session's windows are restored as usual, with their locations and other preferences, but their stored placements are ignored. They open at the default placement, cascaded. It repairs windows that open off screen without dropping them.

Only one GUI process may host a session's windows. The process holds a lock file in the session folder (`windows.lock`) while the session is open. A second GUI process asking for an open session is refused for now. Later it hands over to the running process, which opens the session there (like a browser does when launched again).

## Windows

### Lifecycle

- Every window belongs to exactly one session. There is no window without a session, and the GUI always has at least one open session while it runs.
- A window opened from another window (eg. "New window") gets a new id in the same session. It clones the other window's preferences and browser history (back and forward), and its position is offset like Windows cascades new windows.
- Closing a window while its session has other open windows forgets it: its file is deleted.
- Closing the last window of a session closes the session. That window stays stored, so closing windows one by one only remembers the last one, like browsers do.
- Closing a session at once (switching it, or quitting the app) keeps all of its open windows stored.
- The app quits when no session is open anymore.
- Window files are saved on every change, so after a crash the windows that were open are restored.

### Window placement

A window opens at the first placement found:

1. Its own stored placement, when restored.
2. The placement of the window it was opened from, offset.
3. The session's last placement (`windows.last`), ie. of the window that was moved or resized last.
4. The default placement, centered on the main screen.

The placement is then fitted to the current screens, as today.

### Switching and opening sessions

- "Switch session" in a window closes that window's session (keeping its windows) and opens the target session. If the target session is already open, its windows come to the front.
- "Open session" opens another session next to the open ones, without closing any.
- Other open sessions are not affected by either.

## Terminals

- A terminal belongs to a session, like a window. The CLI never reads or writes `windows/`, the GUI never `terminals/`.
- Restoring a terminal means its location and, maybe, its history.
- Several terminals may use the same session at once, also while the GUI has it open.

## Placement in the code

| Part | Where | Notes |
|---|---|---|
| Host user and Cellini user | `Cellini.UI`: `Users.HostUser`, `Users.CelliniUser` | Paths only. |
| Sessions | `Cellini.UI`: `Sessions.Session`, `ISessionCatalog`, `SessionCatalog`, `SessionSelector`, `SessionNames`, `SessionClientKind` | Shared by the Avalonia client and, later, the CLI. One `Session` instance per session and process. |
| Which windows a session keeps | `Cellini.UI`: `Sessions.SessionWindows` | Holds the windows lock; forgets, keeps and deletes as described in [Lifecycle](#lifecycle). |
| App preferences about sessions | `Cellini.UI`: `Sessions.SessionSettings` | `sessions.startWith`, `sessions.last`. |
| Moving the old keys | `Cellini.UI`: `Sessions.LegacyPreferencesMigration` | Run at every start, only acts if old keys are found. |
| Preferences file with lock and merge on save | `Cellini.UI`: `Preferences.UserPreferences` | Opened once per file and level. |
| Window placement and location | `Cellini.UI`: `Windowing.WindowPlacementStore`, `WindowPlacementResolver`, `Widgets.BrowserLocationTracker` | `window.placement` and `browser.location` in the window preferences, `windows.last` in the session's. |
| Session menu | `Cellini.UI`: `Sessions.IWindowSessionCommands`, `Widgets.SessionMenu.SessionMenuViewModel` | The commands are implemented by the client, one instance per window. |
| Showing the windows of the open sessions | `Cellini.Client.AvlGui`: `Windowing.SessionWindowHost`, `HostedWindow` | Restoring, new windows, switching and opening sessions, shutdown. |
| What a terminal stores | `Cellini.Client.CLI` | Not done. |

Session startup, ie. the catalog, moving the old keys and picking the start session, runs in `Cellini.Client.AvlGui`'s `App.StartDesktop`. The client independent objects the windows share, ie. the node graph and the action resolver, come from the one runtime of the process, which `Main` builds with `Cellini.RT.CelliniRT` and starts before Avalonia, and stops after Avalonia exits.

`Cellini.Core` knows nothing about sessions. If the store should one day group visitors by session, eg. for discovery priorities, it gets an opaque id, not the session model.

## Open questions

- How a terminal is identified across runs: one terminal per session, or named by an option.
- Live updates of shared files: a theme changed in one process is only seen by another after a restart.
- Renaming, deleting and listing sessions, in the GUI and on the command line (eg. `--list-sessions`).
- Handing over to a running GUI process instead of refusing a second one.
- Whether "recently closed windows" are kept, like browsers do.

## References

- Browser profiles (Firefox `-P`, Chrome `--profile-directory`): named, one folder each, one process per profile with a lock (Firefox `parent.lock`), launching again hands over to the running process (Chrome). The startup choice "continue where you left off" vs "new tab" is the `sessions.startWith` preference here. A profile holds its own settings; a Cellini session does not, the app preferences stay shared.
- Browser windows: a new window opened from another one keeps its profile and cascades from its position. Closing windows one by one keeps only the last. Session state is saved continuously, so crashes restore.
- tmux and screen: named sessions that outlive their clients, `new -A -s NAME` attaches or creates, windows belong to the session.
- Windows Terminal: restores persisted window layouts, `wt -w NAME` targets windows.
- VS Code: every setting declares its scope (application, window, resource); windows are restored per workspace.
- Edge Workspaces and Vivaldi sessions: swapping the open set of windows or tabs inside the running app.
- lvl2: user profile, user session and user client, with tracked sessions persisted. There a session belongs to one client; here it spans several.
