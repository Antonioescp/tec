namespace Tec.Core.Services;

/// <summary>
/// Recent focus changes, to know which element had focus at the moment of a keyboard
/// interaction even if focus changed before the interaction is processed.
/// </summary>
/// <remarks>Thread safe: focus changes are recorded on one thread and read on another.</remarks>
public sealed class FocusHistory<T>(int capacity = 64) where T : class
{
    private readonly LinkedList<(DateTimeOffset At, T Item)> _items = new();
    private readonly Lock _lock = new();

    public int Count
    {
        get
        {
            lock (_lock) return _items.Count;
        }
    }

    /// <summary>Records that <paramref name="item"/> received focus at <paramref name="at"/>.</summary>
    public void Add(DateTimeOffset at, T item)
    {
        lock (_lock)
        {
            // Changes are usually recorded in order; one that arrives late is placed where it belongs.
            var node = _items.Last;
            while (node is not null && node.Value.At > at) node = node.Previous;
            if (node is null) _items.AddFirst((at, item));
            else _items.AddAfter(node, (at, item));

            if (_items.Count > capacity) _items.RemoveFirst();
        }
    }

    /// <summary>Item focused at <paramref name="at"/> (the last one known before that moment), or <c>null</c>.</summary>
    public T? GetAt(DateTimeOffset at)
    {
        lock (_lock)
        {
            for (var node = _items.Last; node is not null; node = node.Previous)
                if (node.Value.At <= at) return node.Value.Item;
            return null;
        }
    }
}
