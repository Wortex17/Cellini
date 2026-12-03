using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;
using Cellini.Core.Assets;
using Cellini.Core.Imaging;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.Desktop.Linux;

/// <summary>
/// The freedesktop desktop of Linux. Opens files like GIO based file managers: grouped by their default application (<c>xdg-mime</c>),
/// whose <c>.desktop</c> file decides whether it gets all files at once (<c>%F</c>, <c>%U</c>) or one start per file (<c>%f</c>, <c>%u</c>).
/// Reveals files via the <c>org.freedesktop.FileManager1</c> D-Bus interface (<c>gdbus</c>), or by opening their folders if no file manager answers.
/// </summary>
/// <remarks>
/// Needs <c>xdg-utils</c>; <c>gdbus</c> comes with GLib. Files without a known default application are handed to <c>xdg-open</c> one by one.
/// Application icons are assets, read when first fetched; disposing the shell deletes them.
/// </remarks>
[SupportedOSPlatform("linux")]
public sealed class LinuxDesktopShell : IDesktopShell, IDisposable
{
    /// <param name="assetHost">Holds the icons of the applications</param>
    /// <param name="timeProvider">Measures the age of cached default applications; <c>null</c> for the system time</param>
    public LinuxDesktopShell(ILogger<LinuxDesktopShell> logger, IAssetHost assetHost, TimeProvider? timeProvider = null)
    {
        _logger = logger;
        _defaultEntries = new DesktopShellCache<LinuxDesktopEntry?>(timeProvider ?? TimeProvider.System);
        _icons = new DesktopApplicationIcons(assetHost, logger);
    }

    public string RevealLabel => "Reveal in file manager";

    public async ValueTask<DesktopApplication?> GetDefaultApplicationAsync(string nativePath, CancellationToken cancellationToken = default)
    {
        if (await GetDefaultEntryAsync(nativePath, cancellationToken) is not { } entry)
            return null;
        var iconName = entry.Icon;
        var icon = iconName is null ? null : _icons.GetIcon(iconName, cancellationToken => Task.Run(() => ReadIcon(iconName), cancellationToken));
        return new DesktopApplication(entry.Name, icon);
    }

    public void Dispose() => _icons.Dispose();

    public async Task OpenWithDefaultApplicationsAsync(IReadOnlyList<string> nativePaths, CancellationToken cancellationToken = default)
    {
        var groups = new Dictionary<LinuxDesktopEntry, List<string>>();
        var withoutEntry = new List<string>();
        foreach (var path in nativePaths)
        {
            if (await GetDefaultEntryAsync(path, cancellationToken) is { } entry)
            {
                if (!groups.TryGetValue(entry, out var group))
                    groups.Add(entry, group = []);
                group.Add(path);
            }
            else
            {
                withoutEntry.Add(path);
            }
        }
        _logger.LogInformation("Opening {FileCount} files with {ApplicationCount} default applications, {UnknownCount} via xdg-open",
            nativePaths.Count, groups.Count, withoutEntry.Count);

        foreach (var (entry, paths) in groups)
        {
            foreach (var commandLine in entry.CreateCommandLines(paths))
                StartDetached(commandLine[0], commandLine.Skip(1));
        }
        foreach (var path in withoutEntry)
            StartDetached("xdg-open", [path]);
    }

    public async Task RevealAsync(IReadOnlyList<string> nativePaths, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Revealing {NodeCount} files and folders in the file manager", nativePaths.Count);
        // A GVariant string array; the URIs are percent-encoded, so they contain no quote that would end a string
        var uris = string.Join(", ", nativePaths.Select(path => $"'{LinuxDesktopEntry.ToFileUri(path)}'"));
        var result = await RunAsync("gdbus", ["call", "--session", "--dest", "org.freedesktop.FileManager1", "--object-path", "/org/freedesktop/FileManager1",
            "--method", "org.freedesktop.FileManager1.ShowItems", $"[{uris}]", ""], cancellationToken);
        if (result is { ExitCode: 0 })
            return;

        _logger.LogDebug("No file manager answered on D-Bus, opening the containing folders instead");
        foreach (var folder in nativePaths.Select(path => Path.GetDirectoryName(path) ?? "/").Distinct(StringComparer.Ordinal))
            StartDetached("xdg-open", [folder]);
    }

    /// <returns>The XDG data folders, the user's first, eg. <c>~/.local/share</c>, <c>/usr/share</c></returns>
    private static IReadOnlyList<string> GetDataFolders()
    {
        var dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } home
            ? home
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        var dataFolders = (Environment.GetEnvironmentVariable("XDG_DATA_DIRS") is { Length: > 0 } dirs ? dirs : "/usr/local/share:/usr/share")
            .Split(':', StringSplitOptions.RemoveEmptyEntries);
        return [dataHome, .. dataFolders];
    }

    /// <returns>The <c>.desktop</c> entry of the default application of <paramref name="nativePath"/>, <c>null</c> if unknown</returns>
    private async ValueTask<LinuxDesktopEntry?> GetDefaultEntryAsync(string nativePath, CancellationToken cancellationToken)
    {
        // Files without extension are typed by their content, so they are asked for one by one
        var extension = Path.GetExtension(nativePath);
        var cacheKey = string.IsNullOrEmpty(extension) ? nativePath : extension;
        if (_defaultEntries.TryGetValue(cacheKey, out var cachedEntry))
            return cachedEntry;

        LinuxDesktopEntry? entry = null;
        var mimeType = (await RunAsync("xdg-mime", ["query", "filetype", nativePath], cancellationToken))?.Output.Trim();
        if (!string.IsNullOrEmpty(mimeType))
        {
            var desktopId = (await RunAsync("xdg-mime", ["query", "default", mimeType], cancellationToken))?.Output.Trim();
            if (!string.IsNullOrEmpty(desktopId))
                entry = LoadDesktopEntry(desktopId);
        }
        _logger.LogTrace("Files like {NativePath} open with {ApplicationName}", nativePath, entry?.Name ?? "(unknown)");
        _defaultEntries.SetValue(cacheKey, entry);
        return entry;
    }

    /// <returns>The entry with the desktop file id <paramref name="desktopId"/>, eg. <c>org.gnome.gedit.desktop</c>, from the XDG data folders</returns>
    private LinuxDesktopEntry? LoadDesktopEntry(string desktopId)
    {
        var dataFolders = GetDataFolders();
        // Ids of files in subfolders join the folder names with '-', eg. kde4-kate.desktop for kde4/kate.desktop
        string[] relativePaths = desktopId.Contains('-') ? [desktopId, desktopId.Replace('-', '/')] : [desktopId];
        foreach (var dataFolder in dataFolders)
        {
            foreach (var relativePath in relativePaths)
            {
                var filePath = Path.Combine(dataFolder, "applications", relativePath);
                try
                {
                    if (File.Exists(filePath))
                        return LinuxDesktopEntry.TryParse(File.ReadAllText(filePath), filePath);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    _logger.LogWarning(exception, "Could not read the desktop entry {FilePath}", filePath);
                }
            }
        }
        _logger.LogDebug("Found no desktop entry {DesktopId}", desktopId);
        return null;
    }

    /// <returns>The PNG icon <paramref name="icon"/>, a name in the hicolor theme or an absolute path; <c>null</c> if there is none, only an SVG or no valid PNG</returns>
    /// <remarks>Looks in the hicolor theme, which every theme falls back to, and in the pixmaps folder; the user's theme is not followed.</remarks>
    private EncodedImage? ReadIcon(string icon)
    {
        IEnumerable<string> candidates;
        if (Path.IsPathRooted(icon))
        {
            candidates = [icon];
        }
        else
        {
            var iconFolders = GetDataFolders().Select(folder => Path.Combine(folder, "icons", "hicolor")).ToList();
            candidates = IconSizes
                .SelectMany(size => iconFolders.Select(folder => Path.Combine(folder, size, "apps", icon + ".png")))
                .Append(Path.Combine("/usr/share/pixmaps", icon + ".png"));
        }

        EncodedImage? image = null;
        foreach (var candidate in candidates.Where(candidate => candidate.EndsWith(".png", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                if (File.Exists(candidate) && EncodedImage.TryFromPng(File.ReadAllBytes(candidate), out image))
                    break;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _logger.LogDebug(exception, "Could not read the icon {FilePath}", candidate);
            }
        }
        return image;
    }

    private void StartDetached(string fileName, IEnumerable<string> arguments)
    {
        var startInfo = new ProcessStartInfo(fileName) { UseShellExecute = false };
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);
        try
        {
            _logger.LogDebug("Starting {FileName} {Arguments}", fileName, startInfo.ArgumentList);
            using var process = Process.Start(startInfo);
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            _logger.LogWarning(exception, "Could not start {FileName}", fileName);
        }
    }

    /// <returns>The exit code and standard output of the finished program, <c>null</c> if it could not be started</returns>
    private async Task<(int ExitCode, string Output)?> RunAsync(string fileName, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo(fileName) { UseShellExecute = false, RedirectStandardOutput = true };
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);
        try
        {
            using var process = Process.Start(startInfo);
            if (process is null)
                return null;
            var output = await process.StandardOutput.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);
            return (process.ExitCode, output);
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            _logger.LogWarning(exception, "Could not run {FileName}", fileName);
            return null;
        }
    }

    private readonly ILogger<LinuxDesktopShell> _logger;
    /// <summary>
    /// Icon sizes to look for, the best fit for menus first
    /// </summary>
    private static readonly string[] IconSizes = ["32x32", "48x48", "64x64", "24x24", "128x128", "256x256", "16x16"];

    private readonly DesktopShellCache<LinuxDesktopEntry?> _defaultEntries;
    private readonly DesktopApplicationIcons _icons;
}
