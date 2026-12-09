namespace HCalc.Core;

/// <summary>
/// Undo and redo over whole things, such as the tapes C has ended (2026-12-08 undo and redo
/// design): Undo hands back the previous one and keeps the current one for Redo. Only the
/// newest <c>capacity</c> are kept.
/// </summary>
public sealed class UndoStack<T>(int capacity = 20)
{
    private readonly LinkedList<T> _undo = new();
    private readonly Stack<T> _redo = new();

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    /// <summary>Keeps the one that is being left; the redo is dropped.</summary>
    public void Record(T previous)
    {
        _undo.AddLast(previous);
        if (_undo.Count > capacity)
            _undo.RemoveFirst();
        _redo.Clear();
    }

    /// <summary>The previous one, or default when there is none; the current one is kept for Redo.</summary>
    public T? Undo(T current)
    {
        if (_undo.Last is not { } last)
            return default;

        _undo.RemoveLast();
        _redo.Push(current);
        return last.Value;
    }

    /// <summary>The one Undo left, or default when there is none; the current one goes back on Undo.</summary>
    public T? Redo(T current)
    {
        if (_redo.Count == 0)
            return default;

        _undo.AddLast(current);
        return _redo.Pop();
    }

    /// <summary>Drops what Redo would bring back.</summary>
    public void ClearRedo() => _redo.Clear();

    /// <summary>Forgets everything.</summary>
    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
    }
}
