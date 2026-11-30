namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// One step of a <see cref="NodePath"/>: a name, optionally followed by a facet switch, eg. <c>album:music:</c>.
/// </summary>
/// <param name="Name">The decoded name. Empty only for the root step.</param>
/// <param name="FacetSwitch">
/// The facet context this step switches to, eg. <c>music</c> or <see cref="NodePath.NodeContext"/>.
/// <c>null</c> when the step keeps the context of the step before it.
/// Never a shorthand: <c>::</c> and <c>:.:</c> are resolved when parsing.
/// </param>
public readonly record struct NodePathStep(string Name, string? FacetSwitch = null)
{
    public override string ToString() => FacetSwitch is null ? Name : $"{Name}:{FacetSwitch}:";
}
