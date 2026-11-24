using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Extensions.Logging;
using static Cellini.Core.Desktop.Windows.WindowsShellInterop;

namespace Cellini.Core.Desktop.Windows;

/// <summary>
/// The Windows shell, opening files like Explorer: files of the same folder and type go to their default verb together, via the shell's context menu.
/// So applications registered for several files at once (<c>MultiSelectModel</c> <c>Player</c>, eg. media players) get them in one call,
/// others get one call per file. Reveals files with <c>SHOpenFolderAndSelectItems</c>.
/// </summary>
/// <remarks>
/// The default verb's handler, possibly a third-party shell extension, runs inside Cellini. Each call gets its own STA thread,
/// so a slow handler never blocks the UI. The context menu is queried for the default verb only, so other extensions are not loaded.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class WindowsDesktopShell : IDesktopShell
{
    /// <param name="timeProvider">Measures the age of cached application names; <c>null</c> for the system time</param>
    public WindowsDesktopShell(ILogger<WindowsDesktopShell> logger, TimeProvider? timeProvider = null)
    {
        _logger = logger;
        _applicationNames = new DesktopShellCache<string?>(timeProvider ?? TimeProvider.System);
    }

    public string RevealLabel => "Reveal in Explorer";

    public ValueTask<string?> GetDefaultApplicationNameAsync(string nativePath, CancellationToken cancellationToken = default)
    {
        var extension = Path.GetExtension(nativePath);
        if (string.IsNullOrEmpty(extension))
            return ValueTask.FromResult<string?>(null);
        // Registry lookups, cheap enough for the calling thread
        if (!_applicationNames.TryGetValue(extension, out var name))
        {
            name = QueryApplicationName(extension);
            _logger.LogTrace("Files of type {FileExtension} open with {ApplicationName}", extension, name ?? "(unknown)");
            _applicationNames.SetValue(extension, name);
        }
        return ValueTask.FromResult(name);
    }

    public Task OpenWithDefaultApplicationsAsync(IReadOnlyList<string> nativePaths, CancellationToken cancellationToken = default)
    {
        // One context menu per folder and type, as one menu covers the items of one folder, and the default verb may differ by type
        var groups = nativePaths
            .GroupBy(path => (Folder: Path.GetDirectoryName(path)?.ToUpperInvariant() ?? "", Extension: Path.GetExtension(path).ToUpperInvariant()))
            .Select(group => group.ToList())
            .ToList();
        _logger.LogInformation("Opening {FileCount} files with their default applications, in {GroupCount} groups by folder and type", nativePaths.Count, groups.Count);
        return RunOnShellThreadAsync("open", () =>
        {
            foreach (var group in groups)
                InvokeDefaultVerb(group);
        });
    }

    public Task RevealAsync(IReadOnlyList<string> nativePaths, CancellationToken cancellationToken = default)
    {
        // Drives have no containing folder; they are shown in "This PC"
        var groups = nativePaths
            .GroupBy(path => Path.GetDirectoryName(path) ?? ComputerFolderParsingName, StringComparer.OrdinalIgnoreCase)
            .ToList();
        _logger.LogInformation("Revealing {NodeCount} files and folders in {FolderCount} Explorer windows", nativePaths.Count, groups.Count);
        return RunOnShellThreadAsync("reveal", () =>
        {
            foreach (var group in groups)
                OpenFolderAndSelectItems(group.Key, [.. group]);
        });
    }

    private Task RunOnShellThreadAsync(string operation, Action action)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "The shell failed to {ShellOperation}", operation);
            }
            completion.SetResult();
        })
        {
            IsBackground = true,
            Name = $"Cellini shell {operation}",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task;
    }

    /// <summary>
    /// Runs the default verb of the context menu of <paramref name="files"/>, which are of one folder and type, like Explorer does on Enter
    /// </summary>
    private void InvokeDefaultVerb(IReadOnlyList<string> files)
    {
        var itemIdLists = new List<IntPtr>();
        var childItemIds = new List<IntPtr>();
        IShellFolder? folder = null;
        object? contextMenuObject = null;
        var menu = IntPtr.Zero;
        try
        {
            foreach (var file in files)
            {
                if (SHParseDisplayName(file, IntPtr.Zero, out var itemIdList, 0, out _) is var parseResult and < 0)
                {
                    _logger.LogWarning("The shell does not know {NativePath}, leaving it out: {ErrorMessage}", file, Marshal.GetExceptionForHR(parseResult)?.Message);
                    continue;
                }
                itemIdLists.Add(itemIdList);
                var interfaceId = ShellFolderInterfaceId;
                Marshal.ThrowExceptionForHR(SHBindToParent(itemIdList, ref interfaceId, out var parentFolder, out var childItemId));
                // The child ids point into the full ids, so they stay valid until those are freed
                childItemIds.Add(childItemId);
                if (folder is null)
                    folder = parentFolder;
                else
                    Marshal.ReleaseComObject(parentFolder);
            }
            if (folder is null)
                return;

            var contextMenuId = ContextMenuInterfaceId;
            folder.GetUIObjectOf(IntPtr.Zero, (uint)childItemIds.Count, [.. childItemIds], ref contextMenuId, IntPtr.Zero, out contextMenuObject);
            var contextMenu = (IContextMenu)contextMenuObject;
            menu = CreatePopupMenu();
            Marshal.ThrowExceptionForHR(contextMenu.QueryContextMenu(menu, 0, ContextMenuFirstCommandId, ContextMenuLastCommandId, ContextMenuDefaultOnly));
            var commandId = GetMenuDefaultItem(menu, 0, 0);
            if (commandId < ContextMenuFirstCommandId)
            {
                _logger.LogWarning("The shell offers no default verb for {FileCount} files like {NativePath}", childItemIds.Count, files[0]);
                return;
            }

            var info = new ContextMenuInvokeCommandInfo
            {
                Size = Marshal.SizeOf<ContextMenuInvokeCommandInfo>(),
                Verb = (IntPtr)(commandId - ContextMenuFirstCommandId),
                Show = ShowNormal,
            };
            _logger.LogDebug("Invoking the default verb for {FileCount} files like {NativePath}", childItemIds.Count, files[0]);
            var invokeResult = contextMenu.InvokeCommand(ref info);
            if (invokeResult == ErrorCancelledResult)
                _logger.LogDebug("Opening {NativePath} was cancelled by the user", files[0]);
            else if (invokeResult < 0)
                _logger.LogWarning("The shell failed to open {FileCount} files like {NativePath}: {ErrorMessage}", childItemIds.Count, files[0], Marshal.GetExceptionForHR(invokeResult)?.Message);
        }
        finally
        {
            if (menu != IntPtr.Zero)
                DestroyMenu(menu);
            if (contextMenuObject is not null)
                Marshal.ReleaseComObject(contextMenuObject);
            if (folder is not null)
                Marshal.ReleaseComObject(folder);
            foreach (var itemIdList in itemIdLists)
                CoTaskMemFree(itemIdList);
        }
    }

    /// <summary>
    /// Shows <paramref name="folderPath"/> in Explorer, with <paramref name="items"/> of it selected
    /// </summary>
    private void OpenFolderAndSelectItems(string folderPath, IReadOnlyList<string> items)
    {
        var itemIdLists = new List<IntPtr>();
        var folderItemIdList = IntPtr.Zero;
        try
        {
            Marshal.ThrowExceptionForHR(SHParseDisplayName(folderPath, IntPtr.Zero, out folderItemIdList, 0, out _));
            foreach (var item in items)
            {
                if (SHParseDisplayName(item, IntPtr.Zero, out var itemIdList, 0, out _) >= 0)
                    itemIdLists.Add(itemIdList);
                else
                    _logger.LogWarning("The shell does not know {NativePath}, leaving it out", item);
            }
            _logger.LogDebug("Revealing {NodeCount} items in {NativePath}", itemIdLists.Count, folderPath);
            var result = SHOpenFolderAndSelectItems(folderItemIdList, (uint)itemIdLists.Count, [.. itemIdLists], 0);
            if (result < 0)
                _logger.LogWarning("The shell failed to reveal {NodeCount} items in {NativePath}: {ErrorMessage}", itemIdLists.Count, folderPath, Marshal.GetExceptionForHR(result)?.Message);
        }
        finally
        {
            if (folderItemIdList != IntPtr.Zero)
                CoTaskMemFree(folderItemIdList);
            foreach (var itemIdList in itemIdLists)
                CoTaskMemFree(itemIdList);
        }
    }

    /// <returns>The friendly name of the application opening <paramref name="extension"/>, <c>null</c> if unknown or if the files run themselves, eg. <c>.exe</c></returns>
    private static string? QueryApplicationName(string extension)
    {
        // Programs and scripts are their own command, eg. "%1" %*
        var command = QueryAssociationString(AssociationStringCommand, extension);
        if (command is not null && (command.StartsWith("\"%1\"", StringComparison.Ordinal) || command.StartsWith("%1", StringComparison.Ordinal)))
            return null;
        var name = QueryAssociationString(AssociationStringFriendlyApplicationName, extension);
        return string.IsNullOrWhiteSpace(name) ? null : name;
    }

    private static string? QueryAssociationString(uint associationString, string extension)
    {
        uint length = 0;
        // Asking without a buffer answers S_FALSE with the needed length
        if (AssocQueryString(AssociationFlags, associationString, extension, null, null, ref length) != 1 || length == 0)
            return null;
        var output = new StringBuilder((int)length);
        return AssocQueryString(AssociationFlags, associationString, extension, null, output, ref length) == 0 ? output.ToString() : null;
    }

    private readonly ILogger<WindowsDesktopShell> _logger;
    private readonly DesktopShellCache<string?> _applicationNames;
}
