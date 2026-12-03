using Cellini.Core.Assets;

namespace Cellini.Core.Desktop;

/// <summary>
/// An application of the desktop, eg. the one opening a file type by default
/// </summary>
/// <param name="Name">The name to show, eg. <c>VLC media player</c></param>
/// <param name="Icon">The application's icon, about 32 pixels, an asset whose data is an <see cref="Imaging.EncodedImage"/>; <c>null</c> if it surely has none</param>
public sealed record DesktopApplication(string Name, AssetRef? Icon);
