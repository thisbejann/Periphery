namespace Periphery.Core;

public sealed class WriteRollback
{
    readonly Dictionary<string, Writes> _keys = [];

    sealed class Writes
    {
        public int Started, Pending, NewestSucceeded;
        public readonly SortedList<int, Action> Failed = [];
    }

    public int Begin(string key)
    {
        if (!_keys.TryGetValue(key, out var writes)) _keys[key] = writes = new();
        writes.Pending++;
        return ++writes.Started;
    }

    /// <summary>Returns the undo to run now, or null when nothing needs undoing yet.</summary>
    public Action? Succeeded(string key, int write)
    {
        var writes = _keys[key];
        writes.NewestSucceeded = Math.Max(writes.NewestSucceeded, write);
        return Settle(key, writes);
    }

    /// <summary>Returns the undo to run now, or null while other writes of <paramref name="key"/> are pending.</summary>
    public Action? Failed(string key, int write, Action undo)
    {
        var writes = _keys[key];
        writes.Failed[write] = undo;
        return Settle(key, writes);
    }

    Action? Settle(string key, Writes writes)
    {
        if (--writes.Pending > 0) return null;
        _keys.Remove(key);
        Action? rollback = null;
        foreach (var (write, undo) in writes.Failed)
            if (write > writes.NewestSucceeded) rollback = undo + rollback;
        return rollback;
    }
}
