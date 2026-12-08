namespace Clipwave.Core.Editing.Project;

/// <summary>
/// Document-level undo/redo. Every committed state is a JSON snapshot, so callers get an
/// isolated copy back and cannot corrupt history by editing the returned project. The list
/// is capped at <c>limit</c> states (default 50); the oldest are dropped first.
/// </summary>
public sealed class ProjectHistory
{
    public const int DefaultLimit = 50;

    private readonly int _limit;
    private readonly List<string> _snapshots = new();
    private int _index;

    public ProjectHistory(ClipProject initial, int limit = DefaultLimit)
    {
        ArgumentNullException.ThrowIfNull(initial);
        _limit = Math.Max(1, limit);
        _snapshots.Add(ClipProjectJson.Serialize(initial));
    }

    /// <summary>The state at the cursor, as a fresh copy.</summary>
    public ClipProject Current => ClipProjectJson.Deserialize(_snapshots[_index]);

    public bool CanUndo => _index > 0;
    public bool CanRedo => _index < _snapshots.Count - 1;

    /// <summary>Snapshots currently retained (1 to <c>limit</c>).</summary>
    public int Count => _snapshots.Count;

    /// <summary>
    /// Pushes a new state, dropping any redo branch and the oldest snapshot past the limit.
    /// The project is sanitized/validated first, so history only ever holds valid documents.
    /// </summary>
    public ClipProject Commit(ClipProject next)
    {
        ArgumentNullException.ThrowIfNull(next);
        var snapshot = ClipProjectJson.Serialize(ProjectValidator.Sanitize(next));

        if (_index < _snapshots.Count - 1)
        {
            _snapshots.RemoveRange(_index + 1, _snapshots.Count - _index - 1);
        }

        _snapshots.Add(snapshot);
        if (_snapshots.Count > _limit)
        {
            _snapshots.RemoveRange(0, _snapshots.Count - _limit);
        }

        _index = _snapshots.Count - 1;
        return Current;
    }

    public ClipProject Undo()
    {
        if (!CanUndo) throw new InvalidOperationException("nada para desfazer");
        _index--;
        return Current;
    }

    public ClipProject Redo()
    {
        if (!CanRedo) throw new InvalidOperationException("nada para refazer");
        _index++;
        return Current;
    }
}
