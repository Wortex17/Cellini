# Window layout

Names of the parts of a GUI window. Use them in code, docs and discussions, so a part is called the same everywhere.

```
+--------------------------------------------------------------+
| Location bar                                                 |
+----------------+-----------------------------+---------------+
| Navigator pane | Browser pane                | Inspector     |
|                |                             | pane          |
|                |                             | (not used     |
|                |                             |  yet)         |
+----------------+-----------------------------+---------------+
| Status bar                                                   |
+--------------------------------------------------------------+
```

| Part | Where | Name in code | What it is for | File browser paradigm |
|---|---|---|---|---|
| Location bar | Top, full width | `LocationBar` (`LocationBarViewModel`, `LocationBarWidget`) | Where the browser is and moving from there: history, address, actions of the location. | Back, forward, up, the address field, the actions and refresh buttons |
| Navigator pane | Left, resizable | `NavigatorPane` | Where to go: an overview of the places around the location. | Folder tree (`FolderTreeWidget`) |
| Browser pane | Middle, takes the rest | `BrowserPane` | What is at the location: its children or contents, or an error page. | Folder content (`FolderContentWidget`), error pages |
| Inspector pane | Right | `InspectorPane` | Details on the selection or the location. | Not used yet, there is no code for it. |
| Status bar | Bottom, full width | `StatusBar` (`StatusBarViewModel`, `StatusBarWidget`) | Summary of the Browser pane, the selection's default action, view and window settings. | Item counts, view mode, theme and settings menus |

## Rules

- "Bar" is for the full-width strips, "pane" for the columns between them. The window content as a whole is the facet browser widget (`FacetBrowserWidget`).
- Panes are slots, not widgets. The paradigm decides which widget fills which pane, eg. the file browser puts the folder tree into the Navigator pane; a music browser may put an artist list there.
  So widgets in a pane are named for what they show (`FolderTreeWidget`, `FolderContentWidget`), not after the pane. Their docs say which pane they fill.
- In code the middle pane is always `BrowserPane`, never a bare `Browser`: `Browser` is the `INodeGraphBrowser` the widgets share.
- Pane slots are named elements in `FacetBrowserWidget.axaml` (`x:Name="NavigatorPane"`, `x:Name="BrowserPane"`).
- The Inspector pane gets a slot once something fills it.
- Inside the location bar:
  - the navigation buttons: back, forward, up
  - the address field: breadcrumbs, which turn into a text box for typing a path
  - the actions button and the refresh button
  - "Location" is where the browser is, the "address" is the path shown or typed for it.
- "Navigation pane" is Explorer's name for its tree. Use it only when comparing with Explorer.
- Preference keys keep their owner names when types are renamed, eg. `folderContent.details`, as renaming them drops what users have stored.
