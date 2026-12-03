# Sessions design

Status: draft from design discussion, 2026-11-24. Implemented for the desktop app, see [Implementation status](#implementation-status). Since refactoring step 6d, preferences, sessions and their locks live in Core, as described in `design/UserPreferences.md` of the workspace repository, which is the reference for them. This document describes how the GUI uses them for its windows.

Describes users, sessions and clients (windows, terminals), where their preferences are kept and how windows are restored.
The node model is described separately in `design/NodeGraph.md` of the workspace repository.

## Implementation status

Implemented in `Cellini.Core`, `Cellini.UI` and `Cellini.Client.AvlGui` as described below, see [Placement in the code](#placement-in-the-code).

Verified on the real desktop before step 6d, with the old files per window (Windows 10, Win32 and UI Automation from PowerShell, with the settings folder backed up and restored):

- Two `--window` windows closed one by one: the session keeps only the last. A restart restores it at its placement; maximize, close and restart opens it maximized, and restoring returns to its normal bounds.
- After the process is killed with two windows open, both are restored.
- A second start with an open session exits with code 1 and shows no window.
- `:temp` is deleted when its window closes; a killed temporary session is deleted at the next start.
- `--ignore-window-placement` opens the stored windows centered and cascaded.
- "New window" opens a cascaded copy; "Switch session" closes the session, keeps both its windows and opens the other session's stored windows; "Open session" with a new temporary session opens it next to the open one, and closing its window deletes it.

Since step 6d, temporary sessions are deleted by the cleanup at the next start instead of when their windows close. The flows above were only checked again with `--session :temp` starts, not one by one.

Not verified: shutdown by the OS (log off) and Linux.

Not implemented yet:

- Terminals: a CLI would open its own client kind on the session, but the CLI is not implemented.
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
| Cellini user | The user as Cellini sees it. Owns the AppPreferences and the sessions. For now exactly one per host user. |
| Session | A `UserSession`: a named set of clients and the preferences they share, eg. `default` or `music`. |
| Session selector | What `--session` takes: a session name, or a special selector starting with `:`, eg. `:last`. |
| Client kind | A kind of client opened on a session, eg. `avlgui` for the desktop GUI with all its windows. Has its own ClientPreferences in each session. |
| Window | A GUI window of a desktop client. Has an id that is stable within its session. |
| Terminal | A CLI client, eg. an interactive CLI prompt. |
| Open session | A session with at least one open window in the running GUI process. |
| Preference layer | Where a preference lives: AppPreferences, SessionPreferences or ClientPreferences, see `design/UserPreferences.md`. |

## Host user and Cellini user

A small layer between the two, so they can drift apart later without touching the rest:

- `HostUser` describes the OS account and gives its config root: `%APPDATA%` on Windows, `~/.config` on Linux.
- `CelliniUser` gives the folder of everything Cellini keeps for the user. For now it is created from the host user and its folder is `<config root>/Cellini`.
- Everything else asks the `CelliniUser` for paths, never the host user or `Environment` directly.
- Several Cellini users per host user (like browser profiles for different people) are possible later as subfolders. That is a move of files behind `CelliniUser`, not a change elsewhere.

## Files

```
Cellini/
├── app.json                      AppPreferences of the Cellini user
└── sessions/
    ├── default/
    │   ├── session.json          SessionPreferences
    │   └── clients/
    │       ├── avlgui.lock       Held while a runtime runs the session with the GUI
    │       └── avlgui/
    │           └── default.json  ClientPreferences of the GUI: its windows, column layouts
    ├── music/
    │   └── ...
    ├── .temp.<id>.lock           Held while a runtime holds the temporary session
    └── .temp.<id>/               A temporary session, see :temp
```

- One file per layer. The file layout, locks, atomic writes, merging and live sync are described in `design/UserPreferences.md`.
- Every runtime that has a file open follows it, so eg. a theme changed in one process shows in the others.
- Session names are folder names: valid on Windows and Linux (no `\ / : * ? " < > |`, no trailing dot or space). Names starting with `:` are selectors, names starting with `.` are reserved for Cellini.
- A session folder is created on first use.
- Files of the layout before step 6d (`preferences.json`, `windows/`, `~temp-` folders) are left untouched and no longer read.

## Preference levels

Every preference lives in exactly one layer. There is no general fallback from window to session to app; where a fallback makes sense, it is written out for that preference (see [Window placement](#window-placement)).

The keys of the GUI:

| Key | Layer |
|---|---|
| `appearance.themeMode` | App |
| `sessions.startWith`, `sessions.last` | App |
| `windows.last` | Client `avlgui` |
| `window.<id>.placement`, `window.<id>.browser.location` | Client `avlgui`, one prefix per window |
| `context.<context>.<owner>.*` | Client `avlgui`, eg. column layouts |

Preference contexts (`UserPreferencesContext`, eg. per paradigm or location) are a separate axis within a layer. Column layouts are client kind × context.
The GUI reads and writes these keys through `IUserPreferences` of `Cellini.UI`, over the raw API of the Core stores, as they are only known at runtime.

Existing keys were not moved: the GUI starts with defaults after step 6d.

## Choosing the session

```
--session NAME | :last | :temp | :temp:NAME | :temp:last
```

- `NAME` opens that session, and creates it if it does not exist.
- `:last` opens the session that was used last, ie. the one of the window that had the focus last. Temporary sessions never become the last one.
- `:temp` creates a temporary session; `:temp:NAME` and `:temp:last` create one as a copy of a session. Once no runtime holds it any more, it is deleted by the cleanup at the next start of any runtime.
- Without `--session`, the app preference `sessions.startWith` decides. It holds a selector: `:last` or a session name, eg. `default`.

## Starting

1. Resolve the selector to a session and open it.
2. With `--window`: drop the session's stored windows and open one window per `--window` instead. They are the session's windows from then on, so the next start restores them, not the ones dropped.
3. Otherwise restore the session's windows, ie. every `window.<id>.` prefix in its ClientPreferences. If there are none, open one window at the [fallback placement](#window-placement).

`--window` thus replaces a session's layout. To try something without touching a session, combine it with `:temp`, eg. `--session :temp --window 1200x800`. Dev commands always use `:temp`, so they never change the user's sessions. The snapshot tool keeps its preferences in memory, runs its runtime read-only and opens no session at all.

`--ignore-last-window` becomes `--ignore-window-placement`: the session's windows are restored as usual, with their locations and other preferences, but their stored placements are ignored. They open at the default placement, cascaded. It repairs windows that open off screen without dropping them.

Only one GUI process may host a session's windows. The process holds the lock of its client kind (`clients/avlgui.lock`) while the session is open. A second GUI process asking for an open session is refused for now. Later it hands over to the running process, which opens the session there (like a browser does when launched again). A runtime started with `--preferences readonly` takes no locks and may show a session another process has open.

## Windows

### Lifecycle

- Every window belongs to exactly one session. There is no window without a session, and the GUI always has at least one open session while it runs.
- A window opened from another window (eg. "New window") gets a new id in the same session. It clones the other window's preferences and browser history (back and forward), and its position is offset like Windows cascades new windows.
- Closing a window while its session has other open windows forgets it: its keys are removed.
- Closing the last window of a session closes the session. That window stays stored, so closing windows one by one only remembers the last one, like browsers do.
- Closing a session at once (switching it, or quitting the app) keeps all of its open windows stored.
- The app quits when no session is open anymore.
- Window preferences are saved on every change, so after a crash the windows that were open are restored.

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

- A terminal belongs to a session, like a window. The CLI opens its own client kind, so it never reads or writes the GUI's ClientPreferences, nor the GUI the CLI's.
- Restoring a terminal means its location and, maybe, its history.
- Several terminals may use the same session at once, also while the GUI has it open.

## Placement in the code

| Part | Where | Notes |
|---|---|---|
| Host user and Cellini user | `Cellini.Core`: `Users.HostUser`, `Users.CelliniUser` | Paths only. |
| Preference stores | `Cellini.Core`: `Preferences.IPreferenceStore`, `PreferenceStore`, `PreferenceKey<T>`, `PreferenceLaunchOptions` | One file per layer, with lock, merge, live sync and command line overrides. |
| Sessions | `Cellini.Core`: `Sessions.RuntimePreferences`, `IUserSessionCatalog`, `UserSession`, `UserSessionClient`, `UserSessionSelector` | Shared by every client. `RuntimePreferences` holds the AppPreferences with `sessions.startWith` and `sessions.last`. |
| Untyped preferences for keys known at runtime | `Cellini.UI`: `Preferences.IUserPreferences`, `UserPreferences`, `UserPreferencesScope` | `UserPreferences` adapts a Core store and raises its changes on the UI thread; without a store it stays in memory. |
| Which windows a session keeps | `Cellini.UI`: `Sessions.SessionWindows` | Owns the session and its client while open; forgets and keeps windows as described in [Lifecycle](#lifecycle). |
| Window placement and location | `Cellini.UI`: `Windowing.WindowPlacementStore`, `WindowPlacementResolver`, `Widgets.BrowserLocationTracker` | `placement` and `browser.location` in the window's scope, `windows.last` in the ClientPreferences. |
| Session menu | `Cellini.UI`: `Sessions.IWindowSessionCommands`, `Widgets.SessionMenu.SessionMenuViewModel` | The commands are implemented by the client, one instance per window. |
| Showing the windows of the open sessions | `Cellini.Client.AvlGui`: `Windowing.SessionWindowHost`, `HostedWindow` | Restoring, new windows, switching and opening sessions, shutdown. Opens sessions with the client kind `avlgui`. |
| What a terminal stores | `Cellini.Client.CLI` | Not done. |

Opening the start session runs in `Cellini.Client.AvlGui`'s `App.StartDesktop`, with the `RuntimePreferences` and `IUserSessionCatalog` of the runtime. The runtime cleans up stale temporary sessions when it starts. Everything the windows share, ie. the node graph, the action resolver and the preferences, comes from the one runtime of the process, which `Main` builds with `Cellini.RT.CelliniRT` and starts before Avalonia, and stops after Avalonia exits.

## Open questions

- How a terminal is identified across runs: one terminal per session, or named by an option.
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
