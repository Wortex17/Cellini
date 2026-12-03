using Cellini.Core.Assets;

namespace Cellini.Core.Actions;

/// <summary>
/// What an action hands the nodes to, eg. the application opening files. Named at the end of the action's <see cref="NodeAction.Label"/>.
/// </summary>
/// <param name="Name">The name as it ends the label, eg. <c>VLC media player</c> in <c>Open with VLC media player</c></param>
/// <param name="Icon">The target's icon, eg. the application's, an asset whose data is an <see cref="Imaging.EncodedImage"/>; <c>null</c> for none</param>
public sealed record NodeActionTarget(string Name, AssetRef? Icon);
