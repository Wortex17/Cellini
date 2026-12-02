namespace Cellini.Core.Hosting;

/// <summary>
/// The modules of the runtime, eg. to list them in logs or diagnostics.
/// </summary>
public interface IRuntimeModules
{
    /// <returns>The module instances, in the order they were added</returns>
    IReadOnlyList<ICelliniModule> Modules { get; }
}
