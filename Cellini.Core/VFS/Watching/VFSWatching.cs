using System.IO.Abstractions;
using System.IO.Enumeration;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.VFS.Watching;

/// <summary>
/// The watching of a <see cref="VirtualFileSystem"/>: keeps the subscriptions (<see cref="VFSWatchSubscriptionRegistry"/>), lets the
/// <see cref="VFSWatcherPlanner"/> decide which watchers run, runs them as OS watchers or, for the Windows root, as drive polling,
/// and reports each change to the subscriptions it matches. See design/VFS.md, "Watching".
/// </summary>
/// <remarks>
/// Thread safe. Handlers and state events run on background threads, never under the lock.
/// The plan is made again on every subscribe and dispose, so a disposed subscription may wake up dormant ones.
/// </remarks>
internal sealed class VFSWatching : IDisposable
{
    public VFSWatching(IFileSystem fileSystem, ILogger logger, TimeProvider timeProvider, TimeSpan drivePollInterval, VFSWatchOptions options)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(options.MaxWatcherCount);
        _fileSystem = fileSystem;
        _logger = logger;
        _timeProvider = timeProvider;
        _drivePollInterval = drivePollInterval;
        _options = options;
    }

    /// <exception cref="ArgumentException">When <paramref name="request"/> asks for a file at the root, a filter on a file, or following a folder.</exception>
    /// <exception cref="ObjectDisposedException">When the VFS was disposed.</exception>
    public IVFSWatchSubscription Subscribe(VFSWatchRequest request, Action<VFSChange> handleChange)
    {
        var folderPath = GetFolderPath(request);
        Subscription subscription;
        List<(Subscription Subscription, VFSWatchState State)> stateChanges;
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            subscription = new Subscription(this, request, folderPath, handleChange, _registry.NextSequence());
            _registry.Add(subscription);
            if (!_foldersByPath.ContainsKey(folderPath))
                _foldersByPath.Add(folderPath, CreateFolder(folderPath));
            stateChanges = Replan();
        }
        _logger.LogDebug("Subscribed to the {Target} {Path} for {Reason} with priority {Priority}: {State}",
            request.Target, request.Path, request.Reason, request.Priority, subscription.State);
        RaiseStateChanges(stateChanges);
        return subscription;
    }

    /// <returns>A snapshot of the watchers with their subscriptions</returns>
    public IReadOnlyList<VFSWatcherInfo> GetWatchers()
    {
        lock (_lock)
        {
            return
            [
                .. _foldersByPath.Values.Select(folder =>
                {
                    var subscriptions = _registry.GetByFolder(folder.Path);
                    return new VFSWatcherInfo(folder.Path, GetState(folder), subscriptions.Max(subscription => subscription.Request.Priority),
                    [
                        .. subscriptions.Select(subscription => new VFSWatchSubscriptionInfo(
                            subscription.Path, subscription.Request.Target, subscription.Request.Filter, subscription.Request.Priority, subscription.Request.Reason)),
                    ]);
                }),
            ];
        }
    }

    /// <summary>
    /// Stops all watchers. Subscriptions stay valid to dispose, but report no more changes.
    /// </summary>
    public void Dispose()
    {
        lock (_lock)
        {
            if (_isDisposed)
                return;
            _isDisposed = true;
            foreach (var folder in _foldersByPath.Values)
                StopWatching(folder);
            _foldersByPath.Clear();
            _registry.Clear();
        }
    }

    private static VFSPath GetFolderPath(VFSWatchRequest request)
    {
        if (request.Target == VFSWatchTarget.Folder)
        {
            if (request.IsFollowing)
                throw new ArgumentException($"The folder subscription on '{request.Path}' asks to follow renames, which only file subscriptions do.", nameof(request));
            return request.Path;
        }
        if (request.Filter is not null)
            throw new ArgumentException($"The file subscription on '{request.Path}' has the filter '{request.Filter}'. Only folder subscriptions take a filter.", nameof(request));
        return request.Path.Parent
            ?? throw new ArgumentException($"'{request.Path}' is a root, which has no folder to watch it in. Subscribe to it as a folder instead.", nameof(request));
    }

    private void Unsubscribe(Subscription subscription)
    {
        List<(Subscription Subscription, VFSWatchState State)> stateChanges;
        lock (_lock)
        {
            if (_isDisposed || !_registry.Remove(subscription))
                return;
            stateChanges = Replan();
        }
        _logger.LogTrace("Ended the subscription to the {Target} {Path} for {Reason}", subscription.Request.Target, subscription.Path, subscription.Request.Reason);
        RaiseStateChanges(stateChanges);
    }

    /// <remarks>Must be called under the lock.</remarks>
    private FolderWatch CreateFolder(VFSPath folderPath)
    {
        if (folderPath.Authority.Length > 0)
        {
            _logger.LogDebug("{FolderPath} is on a network share, which cannot be watched yet", folderPath);
            return new FolderWatch(folderPath, null) { IsUnavailable = true };
        }
        try
        {
            return new FolderWatch(folderPath, VirtualFileSystem.ToNativeFolderPath(folderPath));
        }
        catch (ArgumentException exception)
        {
            _logger.LogDebug("{FolderPath} cannot be watched: {ErrorMessage}", folderPath, exception.Message);
            return new FolderWatch(folderPath, null) { IsUnavailable = true };
        }
    }

    /// <summary>
    /// Lets the planner decide which watchers run, starts and stops them accordingly, and updates the states of the subscriptions
    /// </summary>
    /// <returns>The subscriptions whose state changed, with their new state. Subscriptions that just got their first state are not listed.</returns>
    /// <remarks>Must be called under the lock.</remarks>
    private List<(Subscription Subscription, VFSWatchState State)> Replan()
    {
        foreach (var folder in _foldersByPath.Values.Where(folder => _registry.GetByFolder(folder.Path).Count == 0).ToList())
        {
            StopWatching(folder);
            _foldersByPath.Remove(folder.Path);
        }

        // A watcher that fails to start makes its folder unavailable, which frees its place for another one
        bool hasNewUnavailableFolder;
        do
        {
            hasNewUnavailableFolder = false;
            var awakePaths = VFSWatcherPlanner.SelectAwake(_foldersByPath.Values.Select(DescribeForPlanner), _options.MaxWatcherCount);
            foreach (var folder in _foldersByPath.Values)
            {
                if (folder.IsUnavailable)
                    continue;
                if (awakePaths.Contains(folder.Path) && !folder.IsRunning && !StartWatching(folder))
                {
                    folder.IsUnavailable = true;
                    hasNewUnavailableFolder = true;
                }
                else if (!awakePaths.Contains(folder.Path) && folder.IsRunning)
                {
                    StopWatching(folder);
                    _logger.LogDebug("The watcher of {FolderPath} went dormant, as the VFS watches at its capacity of {MaxWatcherCount}", folder.Path, _options.MaxWatcherCount);
                }
            }
        }
        while (hasNewUnavailableFolder);

        var stateChanges = new List<(Subscription Subscription, VFSWatchState State)>();
        foreach (var folder in _foldersByPath.Values)
        {
            var state = GetState(folder);
            foreach (var subscription in _registry.GetByFolder(folder.Path))
            {
                if (subscription.SetState(state))
                    stateChanges.Add((subscription, state));
            }
        }
        return stateChanges;
    }

    /// <remarks>Must be called under the lock.</remarks>
    private VFSWatcherPlanner.Folder DescribeForPlanner(FolderWatch folder)
    {
        var subscriptions = _registry.GetByFolder(folder.Path);
        return new VFSWatcherPlanner.Folder(folder.Path, subscriptions.Max(subscription => subscription.Request.Priority),
            subscriptions.Min(subscription => subscription.Sequence), folder.IsUnavailable);
    }

    private static VFSWatchState GetState(FolderWatch folder)
    {
        if (folder.IsUnavailable)
            return VFSWatchState.Unavailable;
        return folder.IsRunning ? VFSWatchState.Awake : VFSWatchState.Dormant;
    }

    private void RaiseStateChanges(List<(Subscription Subscription, VFSWatchState State)> stateChanges)
    {
        foreach (var (subscription, state) in stateChanges)
        {
            _logger.LogDebug("The subscription to the {Target} {Path} for {Reason} is {State} now", subscription.Request.Target, subscription.Path, subscription.Request.Reason, state);
            try
            {
                subscription.RaiseStateChanged(state);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "A handler of the state of the subscription to {Path} failed", subscription.Path);
            }
        }
    }

    /// <returns>Whether the watcher runs. <c>false</c> if the folder cannot be watched, eg. it vanished, is inaccessible or an unsupported network share.</returns>
    /// <remarks>Must be called under the lock.</remarks>
    private bool StartWatching(FolderWatch folder)
    {
        if (folder.NativePath is null)
        {
            try
            {
                folder.KnownDriveNames = ReadDriveNames();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _logger.LogDebug("Cannot read the drives to watch them: {ErrorMessage}", exception.Message);
            }
            folder.DrivePollTimer = _timeProvider.CreateTimer(_ => PollDrives(folder), null, _drivePollInterval, _drivePollInterval);
            _logger.LogTrace("Started watching the drives every {DrivePollInterval}", _drivePollInterval);
            return true;
        }

        IFileSystemWatcher watcher;
        try
        {
            // Note that Linux inotify watches are limited (fs.inotify.max_user_watches), another reason to only watch what is needed
            watcher = _fileSystem.FileSystemWatcher.New(folder.NativePath);
            watcher.IncludeSubdirectories = false;
            watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.Attributes;
            watcher.Created += (_, e) => HandleWatcherChange(folder, watcher, VFSChangeKind.Created, e.Name, null);
            watcher.Deleted += (_, e) => HandleWatcherChange(folder, watcher, VFSChangeKind.Deleted, e.Name, null);
            watcher.Changed += (_, e) => HandleWatcherChange(folder, watcher, VFSChangeKind.Changed, e.Name, null);
            watcher.Renamed += (_, e) => HandleWatcherChange(folder, watcher, VFSChangeKind.Renamed, e.Name, e.OldName);
            // Buffer overflow or the folder vanished: we no longer know what changed
            watcher.Error += (_, e) =>
            {
                _logger.LogDebug("Watching {FolderPath} failed, reporting an unknown change: {ErrorMessage}", folder.Path, e.GetException().Message);
                HandleWatcherChange(folder, watcher, VFSChangeKind.Unknown, null, null);
            };
            watcher.EnableRaisingEvents = true;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            _logger.LogDebug("Cannot watch {FolderPath} for changes: {ErrorMessage}", folder.Path, exception.Message);
            return false;
        }
        folder.Watcher = watcher;
        _logger.LogTrace("Started watching {FolderPath}", folder.Path);
        return true;
    }

    /// <remarks>Must be called under the lock.</remarks>
    private void StopWatching(FolderWatch folder)
    {
        if (folder.Watcher is { } watcher)
        {
            folder.Watcher = null;
            watcher.Dispose();
            _logger.LogTrace("Stopped watching {FolderPath}", folder.Path);
        }
        if (folder.DrivePollTimer is { } timer)
        {
            folder.DrivePollTimer = null;
            timer.Dispose();
            _logger.LogTrace("Stopped watching the drives");
        }
    }

    private void HandleWatcherChange(FolderWatch folder, IFileSystemWatcher watcher, VFSChangeKind kind, string? name, string? oldName)
    {
        // A watcher only knows names relative to the watched folder, which are plain names without subdirectories
        var change = name is null && kind != VFSChangeKind.Unknown
            ? new VFSChange(folder.Path, VFSChangeKind.Unknown, null)
            : new VFSChange(folder.Path, kind, name, oldName);
        List<Subscription> subscriptions;
        lock (_lock)
        {
            // Events of a stopped watcher may still arrive
            if (folder.Watcher != watcher)
                return;
            subscriptions = TakeMatching(folder, change);
        }
        _logger.LogTrace("{ChangeKind} {EntryName} in {FolderPath}, for {SubscriptionCount} subscriptions", change.Kind, change.Name, folder.Path, subscriptions.Count);
        Notify(subscriptions, change);
    }

    private void PollDrives(FolderWatch folder)
    {
        HashSet<string> driveNames;
        try
        {
            driveNames = ReadDriveNames();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogDebug("Cannot read the drives to check for changes: {ErrorMessage}", exception.Message);
            return;
        }

        var notifications = new List<(VFSChange Change, List<Subscription> Subscriptions)>();
        lock (_lock)
        {
            if (folder.DrivePollTimer is null)
                return; // Stopped meanwhile
            List<VFSChange> changes =
            [
                .. driveNames.Except(folder.KnownDriveNames).Select(driveName => new VFSChange(folder.Path, VFSChangeKind.Created, driveName)),
                .. folder.KnownDriveNames.Except(driveNames).Select(driveName => new VFSChange(folder.Path, VFSChangeKind.Deleted, driveName)),
            ];
            folder.KnownDriveNames = driveNames;
            foreach (var change in changes)
                notifications.Add((change, TakeMatching(folder, change)));
        }

        foreach (var (change, subscriptions) in notifications)
        {
            _logger.LogDebug(change.Kind == VFSChangeKind.Created ? "The drive {DriveName} arrived" : "The drive {DriveName} left", change.Name);
            Notify(subscriptions, change);
        }
    }

    /// <returns>The subscriptions of <paramref name="folder"/> that <paramref name="change"/> concerns. Following subscriptions move along with a rename.</returns>
    /// <remarks>Must be called under the lock.</remarks>
    private List<Subscription> TakeMatching(FolderWatch folder, VFSChange change)
    {
        var matching = new List<Subscription>();
        foreach (var subscription in _registry.GetByFolder(folder.Path))
        {
            if (!subscription.Matches(change))
                continue;
            matching.Add(subscription);
            if (subscription.Request.IsFollowing && change is { Kind: VFSChangeKind.Renamed, OldName: { } oldName, Name: { } newName } && IsSameName(subscription.Path.Name, oldName))
            {
                _logger.LogDebug("The subscription to {Path} follows its file to {NewName}", subscription.Path, newName);
                subscription.Path = folder.Path.Combine(newName);
            }
        }
        return matching;
    }

    private void Notify(List<Subscription> subscriptions, VFSChange change)
    {
        foreach (var subscription in subscriptions)
        {
            try
            {
                subscription.HandleChange(change);
            }
            catch (Exception exception)
            {
                // A failing subscriber must not keep the others from learning about the change
                _logger.LogWarning(exception, "A subscriber failed to handle the change {ChangeKind} {EntryName} in {FolderPath}", change.Kind, change.Name, change.FolderPath);
            }
        }
    }

    private HashSet<string> ReadDriveNames()
    {
        return new HashSet<string>(_fileSystem.DriveInfo.GetDrives().Select(drive => VirtualFileSystem.GetDriveName(drive.Name)), StringComparer.OrdinalIgnoreCase);
    }

    private static bool IsSameName(string? name, string otherName) => string.Equals(name, otherName, VirtualFileSystem.NameComparison);

    /// <summary>
    /// A subscription, as handed out by <see cref="Subscribe"/>
    /// </summary>
    internal sealed class Subscription(VFSWatching watching, VFSWatchRequest request, VFSPath folderPath, Action<VFSChange> handleChange, long sequence) : IVFSWatchSubscription
    {
        public VFSWatchRequest Request { get; } = request;

        /// <remarks>Changed under the lock of <see cref="VFSWatching"/> only, read from any thread.</remarks>
        public VFSPath Path
        {
            get => Volatile.Read(ref _path);
            set => Volatile.Write(ref _path, value);
        }

        public VFSWatchState State => (VFSWatchState)Volatile.Read(ref _state);

        public bool IsDisposed => Volatile.Read(ref _isDisposed) != 0;

        /// <returns>The folder that is watched for it: the requested folder, or the folder of the requested file</returns>
        public VFSPath FolderPath { get; } = folderPath;

        /// <returns>Orders the subscriptions by age, lower is older</returns>
        public long Sequence { get; } = sequence;

        public Action<VFSChange> HandleChange { get; } = handleChange;

        public event EventHandler<VFSWatchStateChangedEventArgs>? StateChanged;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _isDisposed, 1) == 0)
                watching.Unsubscribe(this);
        }

        /// <returns>Whether the state changed from an earlier one, ie. not for the first state</returns>
        /// <remarks>Called under the lock of <see cref="VFSWatching"/>.</remarks>
        public bool SetState(VFSWatchState state)
        {
            var previous = Interlocked.Exchange(ref _state, (int)state);
            return previous != NoState && previous != (int)state;
        }

        public void RaiseStateChanged(VFSWatchState state) => StateChanged?.Invoke(this, new VFSWatchStateChangedEventArgs(state));

        /// <returns>Whether <paramref name="change"/> concerns this subscription. An unknown change concerns every subscription of the folder.</returns>
        public bool Matches(VFSChange change)
        {
            if (change.Kind == VFSChangeKind.Unknown)
                return true;
            if (Request.Target == VFSWatchTarget.File)
                return IsSameName(Path.Name, change.Name!) || (change.OldName is { } oldName && IsSameName(Path.Name, oldName));
            return Request.Filter is not { } filter || MatchesFilter(filter, change.Name!) || (change.OldName is { } previousName && MatchesFilter(filter, previousName));
        }

        private static bool MatchesFilter(string filter, string name)
        {
            return FileSystemName.MatchesSimpleExpression(filter, name, ignoreCase: VirtualFileSystem.NameComparison == StringComparison.OrdinalIgnoreCase);
        }

        private const int NoState = -1;

        private VFSPath _path = request.Path;
        private int _state = NoState;
        private int _isDisposed;
    }

    /// <summary>
    /// A folder the subscriptions need watched, with its watcher while it runs
    /// </summary>
    private sealed class FolderWatch(VFSPath path, string? nativePath)
    {
        public VFSPath Path { get; } = path;

        /// <returns>The native path, <c>null</c> for the Windows root and for unavailable folders</returns>
        public string? NativePath { get; } = nativePath;

        /// <returns>Whether it cannot be watched. Stays so until its last subscription is gone.</returns>
        public bool IsUnavailable { get; set; }

        public bool IsRunning => Watcher is not null || DrivePollTimer is not null;

        public IFileSystemWatcher? Watcher { get; set; }

        public ITimer? DrivePollTimer { get; set; }

        public HashSet<string> KnownDriveNames { get; set; } = [];
    }

    private readonly IFileSystem _fileSystem;
    private readonly ILogger _logger;
    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _drivePollInterval;
    private readonly VFSWatchOptions _options;
    private readonly Lock _lock = new();
    private readonly VFSWatchSubscriptionRegistry _registry = new();
    private readonly Dictionary<VFSPath, FolderWatch> _foldersByPath = [];
    private bool _isDisposed;
}
