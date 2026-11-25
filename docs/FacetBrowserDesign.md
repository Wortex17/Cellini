# Facet browser design

Status: draft from design discussion, 2026-11-24. Partly implemented, see [Implementation status](#implementation-status).

Describes how Cellini models browsable things, how browsers visit them and how Facets are discovered and addressed.
The Explorer-like GUI on top of it is described separately in [FacetBrowserWidget.md](FacetBrowserWidget.md).

## Implementation status

Implemented in `Cellini.Core` as a minimal slice:

| Part | Types | Scope |
|---|---|---|
| Paths | `Paths.NodePath`, `Paths.NodePathSegment` | Parsing and formatting of canonical paths, including `/:` Facet steps and escaping. |
| Nodes | `Nodes.Node`, `Nodes.NodeAttributes`, `Nodes.NodeDescriptor` | One instance per path, GUID per instance, child edges only. |
| Store | `Store.INodeStore`, `Store.NodeStore`, `Store.INodeProvider`, `Store.INodeRootProvider` | Path resolution with ancestor self-discovery, view state leases, children discovery and rediscovery on invalidation, detaching removed nodes, re-keying renamed nodes in place (`RenameChild`). |
| VFS | `VFS.IVirtualFileSystem`, `VFS.VirtualFileSystem`, `VFS.VFSEntry`, `VFS.VFSChange`, `VFS.VFSPaths` | One VFS per app over `System.IO.Abstractions` (`IFileSystem`), so tests run against `MockFileSystem`. Concurrent reads of a folder are shared, listings are cached while the folder is watched, one watcher per folder shared by all subscribers. Changes are reported with kind and names. The Windows root lists the drives and polls for drives arriving and leaving. Native path conversion. |
| VFS component | `VFS.VFSNodeProvider` | Root provider of structural nodes (drives, folders, files) on top of the VFS. Does no IO of its own. Re-keys renamed children, then rediscovers the whole folder on any change. |
| Actions | `Actions.NodeAction`, `Actions.INodeActionResolver`, `Actions.NodeActionResolver`, `Actions.INodeActionProvider`, `Actions.BrowsingNodeActionProvider`, `Browsing.IFacetBrowserHost` | What can be done with nodes, collected from providers and cached. See [Actions](#actions). |
| Images | `Imaging.EncodedImage`, `Imaging.PngEncoder` | Images as immutable encoded files with format and size, eg. application icons, so Core needs no image library and each client decodes them its own way. |
| Desktop shell | `Desktop.IDesktopShell`, `Desktop.Windows.WindowsDesktopShell`, `Desktop.Linux.LinuxDesktopShell`, `Desktop.DesktopShellNodeActionProvider` | Opening files with their default applications and revealing them in the system's file manager, the way the platform's file manager does. |
| Browser | `Browsing.IFacetBrowser`, `Browsing.FacetBrowser` | Location as path, back and forward history, up, refresh, location errors instead of exceptions. Goes back or forward several entries at once; the history can be captured and restored as `NavigationHistory`, eg. to copy it to a new window. Follows renames of the location and its ancestors, history included. |

Not implemented yet:

- Facet links and facet nodes, links, labels, eviction.
- Deriving seen nodes. `NodeViewState` only holds what visitors report, visited and expanded.
- Discovery components from other modules. Children are always owned by their parent's owner.
- Discovery state per contributor, scheduling priorities and concurrency limits.
- UNC paths and the authority part.

## Terms

| Term | Meaning |
|---|---|
| Node | A browsable thing: a folder, a file, an archive entry, an album, a track. Lives in the node store. |
| Node store | Holds every live node, exactly one instance per node. Tracks visitors and drives discovery. |
| Owner | The component that created a node. Only the owner changes the node's own data. |
| Contributor | Any component that adds edges to a node, including the owner. |
| Edge | A relation between nodes, tagged with its contributor. Kinds: child, facet link, link. |
| Facet | A way to view a node, eg. "Archive" or "Music". Has a stable id and a unique short name for paths. |
| Facet node | The target of a facet link. A parallel alternative to its source node, not a child of it. |
| Junction | A facet node that has nothing of its own and only fans out to further facet nodes or links. |
| Visitor | Anything that looks at nodes: an interactive browser, a remote controlled one, a CLI. |
| View state | How a node is used: visited or expanded, reported by visitors, or seen, derived by the store from those. |
| Label | Free-form tag on a node. Several per node. Only used to find nodes. |
| VFS | The virtual file system layer that the core graph is built on. |
| Paradigm | A presentation mode of a client, eg. file browser or music browser. Decides which edges to follow and how to show them. |

## Nodes

- Every node has a GUID per instance. It addresses a live node directly and is not stable: after eviction and re-discovery, or after a restart, the same thing gets a new GUID.
- Every node has a canonical path. It is the only stable address, so bookmarks, history and relocation use paths (see [Paths](#paths)).
- Nodes are owned by exactly one component. Edges on a node may come from any contributor and are tagged with it, so a contributor's edges can be replaced on re-discovery or removed when its module unloads.
- Labels are free-form and per node. A node may have several. Labels do not affect lifetime.
- Discovery state is kept per contributor (eg. not discovered, discovering, discovered, failed), plus an aggregate for UI such as a loading bar. A node may be done for one contributor and still discovering for another.
- Node data and edge lists are replaced as immutable snapshots, as discovery runs in the background while visitors read. Nodes raise change events, which may arrive on any thread.

### Renames

- A rename re-keys the node in place, together with its subtree in the store. Instances survive, visitors stay where they are.
- Owners report renames via `INodeStore.RenameChild`, eg. the VFS component when a watcher reports one. Observed nodes in the subtree are observed again under their new paths.
- Every re-keyed node raises `NodeChangeKinds.Path`, so visitors whose paths run through it can rewrite them. Attributes, eg. a type that follows the extension, update with the rediscovery that follows.
- Watchers do not always report a rename as such (eg. a move out of a watched directory looks like a delete), so remove and add must work as fallback.

## Edges

- **Child**: the parent relation within one owner's hierarchy. A node has at most one parent.
- **Facet link**: a parallel edge from a source node to a facet node. The facet node is anchored to its source: visiting the facet node implies the source.
  Facet nodes may have children, facet links and links of their own.
- **Link**: a reference to an existing node elsewhere.

Hierarchies may run in parallel. Example: `a.mp3` has the folder as its parent. It also has a facet link to a track node, whose parent is the album node. The folder has a facet link to that album node.

Archives are facet nodes too. `a.zip` is a node, `[a.zip Archive]` is a facet node reached by a facet link, and `sub` is a child of the archive node. The archive node is lazy: it starts undiscovered and only opens the zip when children discovery runs.

The graph never collapses facet nodes into their sources. Showing archive contents as children of the zip in a tree view is up to the client.

## Visitors and view states

Browsers are visitors. They report only the nodes they use: the location they visit and the nodes they expand. The store reacts to that and derives everything else.

| View state | Example | Set by | Discovery |
|---|---|---|---|
| Visited | The current location | Visitor | Self and children |
| Expanded | An open tree branch | Visitor | Self and children |
| Seen | The children and link targets of visited and expanded nodes, and their ancestors | Store | Hints, full discovery deferred |

```
root (seen) → … → parent (seen) → location (visited or expanded)
                                    ├─ child (seen)
                                    └─ facet link or link target (seen)
```

- Seen is never reported by visitors. There is no feedback loop from the GUI: which rows a client shows or scrolls to does not reach the store.
  Clients that need costly data for what is on screen, eg. icons or thumbnails, ask for it when they show it.
- Ancestors of any tracked node count as seen. This also covers dependencies across owners, eg. being inside an archive keeps the zip file node tracked, as it is an ancestor of the archive's nodes.
- Tree views may expand many nodes at once. Every expanded node needs a listing and a watcher.

## Discovery

- Discovery components are registered by modules. The VFS component contributes children, the music component contributes album facet links and nodes, and so on.
- The store runs discovery, not the browser. Two visitors expanding the same folder share one discovery run.
- Components get the node and its current view state as input and choose their own depth from that. Eg. music may only consult a cache for a seen node, but list the folder for a visited one.
- Discovery has two scopes:
  - Self: the node exists, its attributes, its own facet links.
  - Children: enumerating what is inside.
- Ancestors of a tracked node are always self-discovered, even when their children are not. Resolving `vfs:///D:/Music/X/01.mp3` discovers `D:`, `Music` and `X` without listing them.
- Seen nodes get hints by default: only data already at hand (name, extension, attributes, size), no IO. Full discovery follows later, eg. once the node is visited or expanded.
- Local configuration files (similar to `desktop.ini`) are cheap to use, as they are children of the activated node and get listed anyway.
- When the VFS reports a change, the affected contributors' results on that node are invalidated and re-run if the node is still tracked.
- Scheduling: priority visited, then expanded, then seen. Runs are cancelled when no visitor needs them anymore. Concurrency is limited. Details are open.
- Persistence and caching are not the store's or the browser's job. A component may use its own cache, eg. a music cache it consults for quick checks.

## Eviction

- Eviction works on node ids.
- Soft eviction fails if the node is in use, ie. tracked by any visitor.
- Hard eviction always succeeds, eg. triggered by a folder delete. Visitors are notified that their nodes are void and relocate by path, eg. by walking up to the closest node that still exists.
- Eviction by label is left to utility extensions, which find nodes by label and evict them soft or hard depending on their other labels. That is a per use case decision.

## Actions

What a user can do with nodes, eg. entering a folder, opening files or a Facet's own operations. Called actions, not verbs: Windows shell verbs are only one source of them.

- A `NodeAction` has a stable id, a label, optional detail and icon name, an order, whether it is a default action, the nodes it applies to and how to run it.
  It may name a target (`NodeActionTarget`), eg. the application opening the files, with an icon (`EncodedImage`). The target's name ends the label, eg. "Open with VLC media player", so clients can show the icon in front of it and text clients use the label as it is.
  It is bound to the nodes and the `NodeActionContext` (browser, browser host) it was resolved for.
- Actions are resolved for a set of nodes at once, eg. a selection, as some depend on the whole set: files of one application open together, several folders open in new windows instead of being entered.
- `INodeActionResolver` is the only thing clients talk to. `NodeActionResolver` is a composite of `INodeActionProvider`s, eg. browsing, the desktop shell and later Facet modules, so clients do not know where actions come from.
  A web client would make it one request, eg. `POST /actions`.
- Providers are registered explicitly (`NodeActionResolvers.CreateDefault`, called by `CoreServices`), as extension discovery is not decided yet. A failing provider is logged and left out.
- The resolver caches the last results while the nodes keep their paths and attributes and the context is the same, at most 30 s, as it cannot see eg. a new default application chosen in the system.
- Several actions of a set may be default actions, each for its part, eg. entering the folder and opening the files of a mixed selection. Enter runs all of them.
- An action may ask before running on several nodes (`ConfirmationQuestion`). Asking is up to the client, which may run the action on single nodes too.

### Desktop shell

`IDesktopShell` opens files with their default applications and reveals files and folders in the system's file manager. One implementation per platform, picked by `DesktopShells.CreateForCurrentPlatform`.

- Windows (`WindowsDesktopShell`) does what Explorer does on Enter: files of one folder and type go to the default verb of the shell's context menu together (`IShellFolder.GetUIObjectOf`, `IContextMenu` with `CMF_DEFAULTONLY`).
  So applications registered for several files at once (`MultiSelectModel` `Player`, eg. media players) get them in one call, the others one call per file.
  The default verb's handler, possibly a third-party shell extension, runs inside Cellini on its own STA thread per call. Reveal uses `SHOpenFolderAndSelectItems`, one Explorer window per folder.
  Application names come from `AssocQueryString` (`ASSOCSTR_FRIENDLYAPPNAME`); files that run themselves, eg. `.exe`, have none.
  Application icons are the ones the shell shows (`IShellItemImageFactory`, 32 px): packaged apps (eg. Photos) by their app id in `shell:AppsFolder`, others by their program file. They are handed out as PNG `EncodedImage`s (`PngEncoder`), so clients need no platform image format.
- Linux (`LinuxDesktopShell`) does what GIO based file managers do: files are grouped by their default application (`xdg-mime`), whose `.desktop` file decides whether it gets all files at once (`%F`, `%U`) or one start per file (`%f`, `%u`).
  Files without a known application go to `xdg-open` one by one. Icons are the `.desktop` file's `Icon` as PNG from the hicolor theme or the pixmaps folder; SVG icons and the user's own theme are not used. Reveal calls `org.freedesktop.FileManager1.ShowItems` via `gdbus`, and opens the folders if no file manager answers. Not run on Linux yet.
- Shells cache applications, with their icons, per file type for 30 s.

## Layering

```
IO abstractions        System.IO.Abstractions (IFileSystem), platform specifics (Windows, Linux)
  VFS                  listing and metadata cache, shared listings, ref-counted watchers
    VFS component      structural nodes wrapping the VFS (folders, files, links)
      node store       nodes, edges, visitors, discovery
```

- The app creates one `CoreServices`, and with it one `VirtualFileSystem`, and hands the VFS to every component that needs file data.
- The VFS keeps state only for folders that are being read or watched. Listings of unwatched folders are read anew on every call, as nothing would tell the VFS that they changed.
- Components that need file data, eg. music, use the VFS directly for now, not the VFS component's nodes. That avoids ordering dependencies between discovery components.
- The VFS deduplicates work, so a listing needed by both the VFS component and the music component is read once.
- An archive component could later implement the VFS for archive contents, so file-based components work inside archives unchanged.
- Network resources are expected to live in the VFS as well.

## Paths

Every node has a canonical path, modelled on the `file` URI scheme (RFC 8089).

- Scheme `vfs`. It denotes the core graph and is the only root for now.
- Local paths have an empty authority. The authority is reserved for network locations later.
- Windows drive letters are the first segment, as in `file` URIs.
- A facet step is a segment starting with `:`, followed by the Facet's short name. Short names are unique, the Facet registry rejects duplicates.

```
vfs:///C:/dir/a.zip
vfs:///C:/dir/a.zip/:archive/sub/inner.zip/:archive/x.txt
vfs:///C:/dir/myalbum/:music/disc1/track1.mp3
vfs:///home/me/myalbum/:music
```

### Escaping

- Name segments percent-encode `%`, `?`, `#` and a leading `:`. A `:` elsewhere in a name stays as is, eg. `10:00:00.log`.
- `/` cannot occur in file names. Other owners (eg. archive entries) must percent-encode it.
- Relative references whose first segment is a facet step need a leading `./`, eg. `./:archive/sub`, as RFC 3986 forbids `:` in the first segment of a relative reference.
- Native Windows paths pasted in (`C:\dir`) are recognised separately and do not support facet steps.

### Parsing and resolving

- Core parses all paths: scheme, authority, decoded segments, facet steps. Components need no parser of their own.
- Owners answer two questions:
  - Segment to node: which child or facet node of a parent a decoded segment denotes. Falls back to children discovery and matching by name. Owners may provide a fast path, eg. checking a single path or looking up a single archive entry.
  - Node to segment: the canonical segment of a node. Core builds canonical paths by walking up the parents.
- Paths are addresses, node ids are identities. Several paths may lead to the same node via links.

## Paradigms

- Paradigms are client side presentation modes. A file browser follows child edges. A music browser follows music facet nodes and links as far as possible, possibly without showing any files.
- Collapsing facet node children into their sources, hiding facet nodes or showing them as tabs is the paradigm's choice.
- Paradigms may use path shorthands, eg. `music://D:/dir/myalbum` for `vfs:///D:/dir/myalbum/:music`, but the canonical path is always the `vfs` form.

## Concerns

- **`..` across facet steps.** In `vfs:///folder/album/:music/disc1/track1.mp3`, `..` from `disc1` lands in the music facet node of the album folder, which is expected. Another `..` lands in the album folder, even though the facet node is not a child of it in fs terms but a parallel alternative. It is unclear whether going up should treat a facet step as a level at all. Kept as a level for now, to be revisited once paradigms use it.
- **Term conflict.** `.claude/CLAUDE.md` describes a Facet as "also referred to as a paradigm". This design separates them: Facets live in Core, paradigms are client presentation modes. The project description needs updating.
- **Tree view load.** Expanding many folders creates many listings and watchers. Linux inotify watches are limited (`fs.inotify.max_user_watches`), so watchers may need a cap.
- **Discovery ordering.** Components building on other components' nodes need either fixed phases or reactive re-runs. Avoided for now by letting components use the VFS directly.
- **Path casing.** Paths that differ only in casing must map to the same node on case-insensitive file systems.
- **Facet chains and cycles.** Facet nodes may have facet links, and links may point back (file, archive, entry, link, file). Allowed by the model; visitors and path resolution must cope with cycles.

## Open questions

- Following a link: does the visitor stay in context (going up returns to where the link was), or end up at the link target's canonical path?
- What browsing a junction shows: navigable children, or a choice of further facets.
- Whether library-style facets spanning many folders are in scope, or only "this node, viewed differently".
- Discovery scheduling policy in detail.
- Extension discovery mechanism (DI, assembly scanning, plugin folder). Undecided, explicit registration until then.
- Syntax for facet ids in paths beyond short names, eg. accepting the full id as an unambiguous fallback.
