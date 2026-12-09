namespace HCalc.Core;

/// <summary>Everything needed to restore the calculator: used for undo snapshots and session resume.</summary>
public sealed record CalcState(
    Tape Tape,
    Op? Pending = null,
    string Entry = "",
    string EntryLabel = "",
    bool EntryIsPercent = false);

/// <summary>Undo and redo over snapshots of the calculator state.</summary>
public sealed class UndoHistory
{
    private readonly Stack<CalcState> _undo = new();
    private readonly Stack<CalcState> _redo = new();

    /// <summary>Records the state before an action; the redo history is dropped.</summary>
    public void Record(CalcState before)
    {
        _undo.Push(before);
        _redo.Clear();
    }

    /// <summary>Steps back one action, or returns null when there is nothing to undo.</summary>
    public CalcState? Undo(CalcState current)
    {
        if (_undo.Count == 0)
        {
            return null;
        }

        var state = _undo.Pop();
        _redo.Push(current);
        return state;
    }

    /// <summary>Steps forward one action, or returns null when there is nothing to redo.</summary>
    public CalcState? Redo(CalcState current)
    {
        if (_redo.Count == 0)
        {
            return null;
        }

        var state = _redo.Pop();
        _undo.Push(current);
        return state;
    }

    /// <summary>Forgets everything.</summary>
    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
    }

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;
}
