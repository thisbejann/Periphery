namespace Periphery.Core;

/// <summary>
/// Runs device writes and undoes the failed ones in the UI. Writes are grouped by target, the state one write
/// sends in full, so a newer success of a target overwrites every older write of it on the device.
/// </summary>
public sealed class WriteRollback(Action<string, Exception> failed, Action cleared)
{
    readonly Dictionary<string, Writes> _targets = [];
    string? _errorTarget;

    sealed class Writes
    {
        public int Started, Pending, NewestSucceeded;
        public readonly SortedList<int, Action> Failed = [];
    }

    /// <summary>
    /// Runs <paramref name="write"/> and reports a failure as <paramref name="what"/>. Once every write of
    /// <paramref name="target"/> settles, undoes the failures newer than the newest success, newest first;
    /// with nothing to undo, clears the error if this target reported the last one.
    /// </summary>
    public async Task RunAsync(string target, string what, Func<Task> write, Action undo)
    {
        if (!_targets.TryGetValue(target, out var writes)) _targets[target] = writes = new();
        writes.Pending++;
        int id = ++writes.Started;
        try
        {
            await write();
            writes.NewestSucceeded = Math.Max(writes.NewestSucceeded, id);
        }
        catch (Exception ex)
        {
            writes.Failed[id] = undo;
            _errorTarget = target;
            failed(what, ex);
        }

        if (--writes.Pending > 0) return;
        _targets.Remove(target);
        Action? rollback = null;
        foreach (var (failure, undoFailure) in writes.Failed)
            if (failure > writes.NewestSucceeded) rollback = undoFailure + rollback;
        if (rollback is not null) rollback();
        else if (_errorTarget is null || _errorTarget == target)
        {
            _errorTarget = null;
            cleared();
        }
    }
}
