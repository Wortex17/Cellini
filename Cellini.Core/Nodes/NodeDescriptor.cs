namespace Cellini.Core.Nodes;

/// <summary>
/// Describes a child node, as reported by a <see cref="Store.INodeProvider"/> during discovery.
/// The store maps descriptors to node instances, reusing existing nodes with the same segment.
/// </summary>
/// <param name="Segment">The decoded, canonical path segment of the child within its parent, eg. the file name.</param>
public sealed record NodeDescriptor(string Segment, NodeAttributes Attributes);
