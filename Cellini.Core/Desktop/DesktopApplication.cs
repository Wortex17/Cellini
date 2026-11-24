using Cellini.Core.Imaging;

namespace Cellini.Core.Desktop;

/// <summary>
/// An application of the desktop, eg. the one opening a file type by default
/// </summary>
/// <param name="Name">The name to show, eg. <c>VLC media player</c></param>
/// <param name="Icon">The application's icon, about 32 pixels; <c>null</c> if it has none or it could not be read</param>
public sealed record DesktopApplication(string Name, EncodedImage? Icon);
