using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Cellini.Core.Assets;
using Cellini.Core.Imaging;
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
/// Application icons are assets, read when first fetched; disposing the shell deletes them.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class WindowsDesktopShell : IDesktopShell, IDisposable
{
    /// <param name="assetHost">Holds the icons of the applications</param>
    /// <param name="timeProvider">Measures the age of cached applications; <c>null</c> for the system time</param>
    public WindowsDesktopShell(ILogger<WindowsDesktopShell> logger, IAssetHost assetHost, TimeProvider? timeProvider = null)
    {
        _logger = logger;
        _applications = new DesktopShellCache<DesktopApplication?>(timeProvider ?? TimeProvider.System);
        _icons = new DesktopApplicationIcons(assetHost, logger);
    }

    public string RevealLabel => "Reveal in Explorer";

    public async ValueTask<DesktopApplication?> GetDefaultApplicationAsync(string nativePath, CancellationToken cancellationToken = default)
    {
        var extension = Path.GetExtension(nativePath);
        if (string.IsNullOrEmpty(extension))
            return null;
        if (_applications.TryGetValue(extension, out var application))
            return application;
        application = await RunOnShellThreadAsync("look up the default application", () => QueryApplication(extension));
        _logger.LogTrace("Files of type {FileExtension} open with {ApplicationName}, icon {Icon}", extension, application?.Name ?? "(unknown)", application?.Icon);
        _applications.SetValue(extension, application);
        return application;
    }

    public void Dispose() => _icons.Dispose();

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
        => RunOnShellThreadAsync<object?>(operation, () =>
        {
            action();
            return null;
        });

    /// <returns>The result of <paramref name="function"/>; <c>default</c> if it failed, which is logged</returns>
    private Task<T?> RunOnShellThreadAsync<T>(string operation, Func<T?> function)
    {
        var completion = new TaskCompletionSource<T?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var result = default(T);
            try
            {
                result = function();
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "The shell failed to {ShellOperation}", operation);
            }
            completion.SetResult(result);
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

    /// <returns>The application opening <paramref name="extension"/>, <c>null</c> if unknown or if the files run themselves, eg. <c>.exe</c></returns>
    private DesktopApplication? QueryApplication(string extension)
    {
        // Programs and scripts are their own command, eg. "%1" %*
        var command = QueryAssociationString(AssociationStringCommand, extension);
        if (command is not null && (command.StartsWith("\"%1\"", StringComparison.Ordinal) || command.StartsWith("%1", StringComparison.Ordinal)))
            return null;
        var name = QueryAssociationString(AssociationStringFriendlyApplicationName, extension);
        if (string.IsNullOrWhiteSpace(name))
            return null;
        // Packaged apps (eg. Photos) by their app id in the apps folder, as they have no program file of their own, others by their program file
        var applicationId = QueryAssociationString(AssociationStringApplicationId, extension);
        var executable = QueryAssociationString(AssociationStringExecutable, extension);
        string[] candidates = [.. new[] { applicationId is null ? null : @"shell:AppsFolder\" + applicationId, executable }.OfType<string>()];
        // Reading the icon may load the application's file, so it runs in the background, and only once it is fetched
        var icon = candidates.Length == 0
            ? null
            : _icons.GetIcon(candidates[0], _ => RunOnShellThreadAsync("read the icon of " + name, () => ReadApplicationIcon(candidates)));
        return new DesktopApplication(name, icon);
    }

    /// <returns>The icon the shell shows for the first of <paramref name="candidates"/> that has one, <c>null</c> if none has</returns>
    private EncodedImage? ReadApplicationIcon(IReadOnlyList<string> candidates)
    {
        foreach (var candidate in candidates)
        {
            try
            {
                if (TryReadShellItemIcon(candidate) is { } icon)
                    return icon;
            }
            catch (Exception exception) when (exception is COMException or InvalidCastException or ArgumentException)
            {
                // The application still gets its name, only without icon
                _logger.LogWarning(exception, "Could not read the icon of {IconCandidate}", candidate);
            }
        }
        _logger.LogDebug("Found no application icon, tried {IconCandidates}", candidates);
        return null;
    }

    /// <returns>The icon the shell shows for the item <paramref name="parsingName"/>, eg. a program file; <c>null</c> if it has none</returns>
    private static EncodedImage? TryReadShellItemIcon(string parsingName)
    {
        var interfaceId = ShellItemImageFactoryInterfaceId;
        if (SHCreateItemFromParsingName(parsingName, IntPtr.Zero, ref interfaceId, out var factory) < 0)
            return null;
        try
        {
            if (factory.GetImage(new WindowsShellInterop.Size { Width = IconSize, Height = IconSize }, ImageIconOnly, out var bitmap) < 0)
                return null;
            try
            {
                return ToPng(bitmap);
            }
            finally
            {
                DeleteObject(bitmap);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(factory);
        }
    }

    private static EncodedImage? ToPng(IntPtr bitmap)
    {
        if (GetObject(bitmap, Marshal.SizeOf<BitmapObject>(), out var bitmapObject) == 0 || bitmapObject.Width <= 0 || bitmapObject.Height == 0)
            return null;
        var width = bitmapObject.Width;
        var height = Math.Abs(bitmapObject.Height);
        // A negative height asks for the rows top-down; 40 is the size of the header without the colour masks
        var header = new BitmapInfoHeader { Size = 40, Width = width, Height = -height, Planes = 1, BitCount = 32 };
        var pixels = new byte[width * height * 4];
        var deviceContext = GetDC(IntPtr.Zero);
        try
        {
            if (GetDIBits(deviceContext, bitmap, 0, (uint)height, pixels, ref header, 0) == 0)
                return null;
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, deviceContext);
        }
        FixAlpha(pixels);
        return PngEncoder.EncodeBgra(width, height, pixels);
    }

    /// <summary>
    /// Turns the shell's pixels into plain BGRA: bitmaps without any alpha become opaque, premultiplied ones are divided by their alpha
    /// </summary>
    /// <remarks>The shell does not say whether its pixels are premultiplied; a colour brighter than its alpha proves they are not.</remarks>
    private static void FixAlpha(byte[] pixels)
    {
        var hasAlpha = false;
        var isPremultiplied = true;
        for (var index = 0; index < pixels.Length; index += 4)
        {
            var alpha = pixels[index + 3];
            hasAlpha |= alpha != 0;
            if (pixels[index] > alpha || pixels[index + 1] > alpha || pixels[index + 2] > alpha)
                isPremultiplied = false;
        }
        for (var index = 0; index < pixels.Length; index += 4)
        {
            var alpha = pixels[index + 3];
            if (!hasAlpha)
            {
                pixels[index + 3] = 255;
            }
            else if (isPremultiplied && alpha is > 0 and < 255)
            {
                for (var channel = 0; channel < 3; channel++)
                    pixels[index + channel] = (byte)Math.Min(255, pixels[index + channel] * 255 / alpha);
            }
        }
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
    /// <summary>
    /// Icons are read at 32 pixels, enough for 16 pixel menu icons at twice the usual scale
    /// </summary>
    private const int IconSize = 32;

    private readonly DesktopShellCache<DesktopApplication?> _applications;
    private readonly DesktopApplicationIcons _icons;
}
