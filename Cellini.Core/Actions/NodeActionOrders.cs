namespace Cellini.Core.Actions;

/// <summary>
/// Positions of the actions that come with Cellini, see <see cref="NodeAction.Order"/>. Leaves room for actions of other providers in between.
/// </summary>
public static class NodeActionOrders
{
    public const int Enter = 0;

    public const int Open = 100;

    public const int Reveal = 1000;
}
