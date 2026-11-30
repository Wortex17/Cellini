namespace Cellini.Core.VFS;

/// <summary>
/// The native path conventions a <see cref="VFSPath"/> is parsed and converted with.
/// </summary>
/// <remarks>
/// Defaults to <see cref="VFSPath.CurrentFlavor"/>. Passing it explicitly is mostly useful for tests.
/// </remarks>
public enum VFSPathFlavor
{
    /// <summary>
    /// Drives (<c>C:\</c>), UNC paths (<c>\\server\share</c>), <c>\</c> and <c>/</c> as separators, drive letters in upper case.
    /// </summary>
    Windows,

    /// <summary>
    /// Linux and macOS: a single root <c>/</c>, <c>/</c> as the only separator, <c>\</c> is part of a name.
    /// </summary>
    Unix,
}
