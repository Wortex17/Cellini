# Node actions

What a user can do with nodes, eg. entering a folder, opening files or a Facet's own operations. Called actions, not verbs: Windows shell verbs are only one source of them.
Actions work on the nodes of the node graph (`INode`, see design/NodeGraph.md in the workspace repository). The browsing and desktop shell providers read the `fs` Facet through `FsNodes`.

- A `NodeAction` has a stable id, a label, optional detail and icon name, an order, whether it is a default action, the nodes it applies to and how to run it.
  It may name a target (`NodeActionTarget`), eg. the application opening the files, with an icon (`EncodedImage`). The target's name ends the label, eg. "Open with VLC media player", so clients can show the icon in front of it and text clients use the label as it is.
  It is bound to the nodes and the `NodeActionContext` (browser, browser host) it was resolved for.
- Actions are resolved for a set of nodes at once, eg. a selection, as some depend on the whole set: files of one application open together, several folders open in new windows instead of being entered.
- `INodeActionResolver` is the only thing clients talk to. `NodeActionResolver` is a composite of `INodeActionProvider`s, eg. browsing, the desktop shell and later Facet modules, so clients do not know where actions come from.
  A web client would make it one request, eg. `POST /actions`.
- Providers are services of the runtime: the barebones setup (`CelliniHostBuilder`) adds the browsing provider, and the desktop shell's provider if there is a shell. Modules add their own. A failing provider is logged and left out.
- The resolver caches the last results while the nodes keep their paths and the facet data of their fnodes and the context is the same, at most 30 s, as it cannot see eg. a new default application chosen in the system.
- Several actions of a set may be default actions, each for its part, eg. entering the folder and opening the files of a mixed selection. Enter runs all of them.
- A node gets at most one default action: the resolver keeps an action default only if none of its nodes is covered by a default action ordered before it. So Enter on a zip file browses into it, and "Open with …" stays a further action.
- An action may ask before running on several nodes (`ConfirmationQuestion`). Asking is up to the client, which may run the action on single nodes too.

## Browsing

`BrowsingNodeActionProvider` reads nodes as entries (`EntryNodes`, over `IEntryFacetData`), so folders on disk and folders in private trees, eg. in archives, are browsed alike.

- Enter (`cellini.enter`) navigates into a single container. A cnode in a private tree is entered as its fnode of that tree's Facet, eg. `a.zip:archive:/sub`, which lists its children.
- Several containers open in new browsers (`cellini.open-in-new-browsers`), after asking.
- A single node that is no container is offered "Browse as <Facet>" (`cellini.browse-as.<facet>`) for every Facet with a private tree it has or could have, eg. "Browse as archive" for a zip file. Facets with private trees are declared by their providers (`IFacetProvider.PrivateTreeFacets`), and probed through the graph. The first of them is a default action.

## Desktop shell

`IDesktopShell` opens files with their default applications and reveals files and folders in the system's file manager. One implementation per platform, picked by `DesktopShells.CreateForCurrentPlatform`.

- Windows (`WindowsDesktopShell`) does what Explorer does on Enter: files of one folder and type go to the default verb of the shell's context menu together (`IShellFolder.GetUIObjectOf`, `IContextMenu` with `CMF_DEFAULTONLY`).
  So applications registered for several files at once (`MultiSelectModel` `Player`, eg. media players) get them in one call, the others one call per file.
  The default verb's handler, possibly a third-party shell extension, runs inside Cellini on its own STA thread per call. Reveal uses `SHOpenFolderAndSelectItems`, one Explorer window per folder.
  Application names come from `AssocQueryString` (`ASSOCSTR_FRIENDLYAPPNAME`); files that run themselves, eg. `.exe`, have none.
  Application icons are the ones the shell shows (`IShellItemImageFactory`, 32 px): packaged apps (eg. Photos) by their app id in `shell:AppsFolder`, others by their program file. They are handed out as PNG `EncodedImage`s (`PngEncoder`), so clients need no platform image format.
- Linux (`LinuxDesktopShell`) does what GIO based file managers do: files are grouped by their default application (`xdg-mime`), whose `.desktop` file decides whether it gets all files at once (`%F`, `%U`) or one start per file (`%f`, `%u`).
  Files without a known application go to `xdg-open` one by one. Icons are the `.desktop` file's `Icon` as PNG from the hicolor theme or the pixmaps folder; SVG icons and the user's own theme are not used. Reveal calls `org.freedesktop.FileManager1.ShowItems` via `gdbus`, and opens the folders if no file manager answers. Not run on Linux yet.
- Shells cache applications, with their icons, per file type for 30 s.
