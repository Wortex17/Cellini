namespace Cellini.Core.Desktop;

/// <summary>
/// The desktop of the operating system: default applications and the system's file manager.
/// Opens files the way the system's file manager does, eg. Explorer on Windows.
/// </summary>
/// <remarks>
/// Thread-safe. Methods run their blocking work in the background, so they may be called from the UI thread.
/// Paths are native, absolute paths of existing files or folders.
/// </remarks>
public interface IDesktopShell
{
    /// <returns>The label of <see cref="RevealAsync"/>, eg. <c>Reveal in Explorer</c></returns>
    string RevealLabel { get; }

    /// <returns>The application that opens <paramref name="nativePath"/> by default, with name and icon, eg. <c>Notepad++</c>;
    /// <c>null</c> if unknown or if the file opens itself, eg. a program</returns>
    /// <remarks>Cached per file type, so it is cheap for many files of the same type. The first lookup of a type may read the application's icon.</remarks>
    ValueTask<DesktopApplication?> GetDefaultApplicationAsync(string nativePath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens the files with their default applications. Files that open with the same application are handed to it together where it supports that,
    /// eg. a media player gets one playlist instead of one call per file.
    /// </summary>
    /// <remarks>Failures to open single files are logged, not thrown. The system may show its own dialogs, eg. to pick an application for an unknown type.</remarks>
    Task OpenWithDefaultApplicationsAsync(IReadOnlyList<string> nativePaths, CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens the folders containing the given files or folders in the system's file manager, with them selected.
    /// Opens one file manager window per containing folder.
    /// </summary>
    /// <remarks>Failures are logged, not thrown.</remarks>
    Task RevealAsync(IReadOnlyList<string> nativePaths, CancellationToken cancellationToken = default);
}
