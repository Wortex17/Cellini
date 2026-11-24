namespace Cellini.Core.Paths;

/// <summary>
/// One decoded step of a <see cref="NodePath"/>: either a name, or a Facet step.
/// </summary>
/// <param name="Name">The decoded name, or the short Facet name for a Facet step. Never empty.</param>
/// <param name="IsFacetStep">Whether this step switches to a Facet (written as <c>/:name</c>) instead of naming a child.</param>
public readonly record struct NodePathSegment(string Name, bool IsFacetStep = false)
{
    public override string ToString() => IsFacetStep ? $":{Name}" : Name;
}
