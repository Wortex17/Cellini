namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// The outcome of <see cref="INodeGraph.PinAndMaterializeAsync"/>: the pin, which the caller owns, and the materialization result.
/// </summary>
/// <param name="Pin">Stays in place also if materializing failed, so it holds the node once it exists. Dispose it to remove it.</param>
public sealed record PinnedMaterializationResult(PinHandle Pin, MaterializationResult Result);
