using System.Collections.ObjectModel;

namespace Cellini.GUILib.Collections;

public static class ObservableCollectionExtensions
{
    /// <summary>
    /// Changes <paramref name="collection"/> to contain exactly <paramref name="desiredItems"/>, in that order,
    /// with minimal removes, moves and inserts. Compares items by reference.
    /// </summary>
    /// <remarks>Unlike clearing and refilling, keeps selection and realized containers of unchanged items in item controls.</remarks>
    /// <returns>The items that were removed.</returns>
    public static List<T> SyncTo<T>(this ObservableCollection<T> collection, IReadOnlyList<T> desiredItems) where T : class
    {
        var desiredSet = new HashSet<T>(desiredItems, ReferenceEqualityComparer.Instance);
        var removedItems = new List<T>();
        for (var index = collection.Count - 1; index >= 0; index--)
        {
            if (desiredSet.Contains(collection[index]))
                continue;
            removedItems.Add(collection[index]);
            collection.RemoveAt(index);
        }

        for (var index = 0; index < desiredItems.Count; index++)
        {
            var desiredItem = desiredItems[index];
            if (index < collection.Count && ReferenceEquals(collection[index], desiredItem))
                continue;

            var currentIndex = IndexOfReference(collection, desiredItem, index + 1);
            if (currentIndex >= 0)
                collection.Move(currentIndex, index);
            else
                collection.Insert(index, desiredItem);
        }
        return removedItems;
    }

    private static int IndexOfReference<T>(ObservableCollection<T> collection, T item, int startIndex) where T : class
    {
        for (var index = startIndex; index < collection.Count; index++)
        {
            if (ReferenceEquals(collection[index], item))
                return index;
        }
        return -1;
    }
}
