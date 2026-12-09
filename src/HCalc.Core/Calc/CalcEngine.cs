using System.Globalization;

namespace HCalc.Core;

/// <summary>
/// The calculator: a keypad state machine over a tape (§7.2). Every action that changes the
/// tape is one undo step and one save; typing digits changes nothing in the tape.
/// </summary>
public sealed class CalcEngine
{
    /// <summary>How many digits an entry may hold (§7.2).</summary>
    public const int MaxEntryDigits = 16;

    /// <summary>How many characters a label may hold (§7.3).</summary>
    public const int MaxLabelLength = 100;

    private readonly TimeProvider _time;
    private readonly UndoHistory _history = new();

    private Tape _tape;
    private Op? _pending;
    private string _entry = "";
    private string _entryLabel = "";
    private bool _entryIsPercent;

    public CalcEngine(TimeProvider time, CalcState? state = null)
    {
        _time = time;
        _tape = state?.Tape ?? Tape.Empty(time.GetLocalNow().LocalDateTime);
        _pending = state?.Pending;
        _entry = state?.Entry ?? "";
        _entryLabel = state?.EntryLabel ?? "";
        _entryIsPercent = state?.EntryIsPercent ?? false;
    }

    /// <summary>
    /// A calculator for a tape that was reopened from disk: the pending operator is <c>+</c>,
    /// so typing a number adds it (§8.7).
    /// </summary>
    public static CalcEngine ForReopened(TimeProvider time, Tape tape)
        => new(time, new CalcState(tape, Op.Add));

    /// <summary>The whole calculator state.</summary>
    public CalcState State => new(_tape, _pending, _entry, _entryLabel, _entryIsPercent);

    /// <summary>Raised after every key and every edit.</summary>
    public event EventHandler? StateChanged;

    /// <summary>Raised once after every change to the tape; drives saving.</summary>
    public event EventHandler? TapeCommitted;

    /// <summary>The tape.</summary>
    public Tape Tape => _tape;

    /// <summary>The raw text of the entry being typed, e.g. "-12.5"; empty when there is none.</summary>
    public string Entry => _entry;

    /// <summary>The label for the line being typed.</summary>
    public string EntryLabel
    {
        get => _entryLabel;
        set
        {
            var text = value ?? "";
            if (text.Length > MaxLabelLength)
            {
                text = text[..MaxLabelLength];
            }

            if (_entryLabel == text)
            {
                return;
            }

            _entryLabel = text;
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>True when the entry being typed is a percent entry.</summary>
    public bool EntryIsPercent => _entryIsPercent;

    /// <summary>The operator waiting for the next entry; null when there is none.</summary>
    public Op? Pending => _pending;

    /// <summary>
    /// The number on the display: the entry while typing (a percent entry shows its resolved
    /// value), otherwise the tape's running total. Null when there is an error.
    /// </summary>
    public decimal? DisplayValue
    {
        get
        {
            if (_entry.Length > 0)
            {
                if (!TryParseEntry(out var value))
                {
                    return null;
                }

                if (!_entryIsPercent)
                {
                    return value;
                }

                var total = Evaluator.Final(_tape.Lines).RunningTotal ?? 0m;
                return Evaluator.ResolvePercent(total, _pending ?? Op.Start, value);
            }

            return Evaluator.Final(_tape.Lines).RunningTotal;
        }
    }

    /// <summary>Why the display shows an error; null when it shows a number.</summary>
    public CalcError? DisplayError
    {
        get
        {
            if (DisplayValue is not null)
            {
                return null;
            }

            return _entry.Length > 0 ? CalcError.InvalidLine : Evaluator.Final(_tape.Lines).Error;
        }
    }

    /// <summary>The expression line, e.g. "610.50 +"; empty when no operator is pending.</summary>
    public string ExpressionText
    {
        get
        {
            if (_pending is null)
            {
                return "";
            }

            var total = Evaluator.Final(_tape.Lines).RunningTotal;
            var text = total is null ? "" : total.Value.ToString(CultureInfo.InvariantCulture);
            return $"{text} {OpSymbol(_pending.Value)}";
        }
    }

    /// <summary>Adds a digit to the entry.</summary>
    public void Digit(char d)
    {
        if (d is < '0' or > '9')
        {
            return;
        }

        if (DigitCount(_entry) >= MaxEntryDigits)
        {
            return;
        }

        _entry += d;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// The 00 key: two zeros. An empty entry gets one zero and a lone zero gets none, so the
    /// entry never starts with 00; the digit limit still applies.
    /// </summary>
    public void DoubleZero()
    {
        var body = _entry.StartsWith('-') ? _entry[1..] : _entry;
        if (body.Length == 0)
        {
            Digit('0');
            return;
        }

        if (body == "0")
        {
            return;
        }

        Digit('0');
        Digit('0');
    }

    /// <summary>Adds the decimal point; an empty entry becomes "0.".</summary>
    public void DecimalPoint()
    {
        if (_entry.Contains('.'))
        {
            return;
        }

        _entry += _entry.Length == 0 || _entry == "-" ? "0." : ".";
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Removes the last character of the entry.</summary>
    public void Backspace()
    {
        if (_entry.Length == 0)
        {
            return;
        }

        _entry = _entry[..^1];
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Clears the entry being typed; the tape and the pending operator stay. One undo step,
    /// so a CE pressed by mistake can be taken back (2026-12-08 undo and redo design).
    /// </summary>
    public void ClearEntry()
    {
        if (_entry.Length > 0)
        {
            Record(State);
        }

        _entry = "";
        _entryIsPercent = false;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Negates the entry, or the displayed result when nothing is being typed.</summary>
    public void Negate()
    {
        if (_entry.Length > 0)
        {
            _entry = _entry.StartsWith('-') ? _entry[1..] : "-" + _entry;
        }
        else
        {
            var display = DisplayValue;
            if (display is null)
            {
                return;
            }

            _entry = (-display.Value).ToString(CultureInfo.InvariantCulture);
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Makes the entry a percent entry.</summary>
    public void Percent()
    {
        if (_entry.Length == 0)
        {
            return;
        }

        _entryIsPercent = true;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Presses an operator: the entry is committed first, then the operator waits.</summary>
    public void Operator(Op op)
    {
        if (op is not (Op.Add or Op.Subtract or Op.Multiply or Op.Divide))
        {
            return;
        }

        if (_entry.Length > 0)
        {
            var before = State;
            CommitEntry();
            _pending = op;
            Record(before);
            TapeCommitted?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            _pending = op;
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Presses <c>=</c>: the entry is committed and a total line is added.</summary>
    public void Equals()
    {
        var before = State;
        var changed = false;

        if (_entry.Length > 0)
        {
            CommitEntry();
            changed = true;
        }

        if (_tape.Lines.Count > 0 && _tape.Lines[^1].Op != Op.Total)
        {
            _tape = _tape with { Lines = _tape.Lines.Add(new TapeLine(Op.Total, 0)) };
            changed = true;
        }

        _pending = null;

        if (changed)
        {
            Record(before);
            TapeCommitted?.Invoke(this, EventArgs.Empty);
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Ends the tape and starts a fresh, empty one.</summary>
    public void Clear()
    {
        _tape = Tape.Empty(_time.GetLocalNow().LocalDateTime);
        _pending = null;
        _entry = "";
        _entryLabel = "";
        _entryIsPercent = false;
        _history.Clear();
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Pastes numbers: one becomes the entry, several become lines (§10).</summary>
    public void Paste(IReadOnlyList<decimal> values)
    {
        if (values.Count == 0)
        {
            return;
        }

        if (values.Count == 1)
        {
            _entry = values[0].ToString(CultureInfo.InvariantCulture);
            StateChanged?.Invoke(this, EventArgs.Empty);
            return;
        }

        var before = State;
        var lines = _tape.Lines;
        var op = _pending ?? (lines.Count == 0 ? Op.Start : Op.Add);

        foreach (var value in values)
        {
            lines = lines.Add(new TapeLine(op, value));
            op = Op.Add;
        }

        _tape = _tape with { Lines = lines };
        _pending = null;
        Record(before);
        TapeCommitted?.Invoke(this, EventArgs.Empty);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Changes the tape; one undo step, one save.</summary>
    public void Edit(Func<Tape, Tape> change)
    {
        var before = State;
        _tape = change(_tape);
        Record(before);
        TapeCommitted?.Invoke(this, EventArgs.Empty);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Steps back one action.</summary>
    public void Undo()
    {
        var state = _history.Undo(State);
        if (state is null)
        {
            return;
        }

        ApplyState(state);
        TapeCommitted?.Invoke(this, EventArgs.Empty);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Steps forward one action.</summary>
    public void Redo()
    {
        var state = _history.Redo(State);
        if (state is null)
        {
            return;
        }

        ApplyState(state);
        TapeCommitted?.Invoke(this, EventArgs.Empty);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Takes over a tape from outside the calculator (a reload or a conflict). The entry, the
    /// pending operator, the label and the percent flag stay as they are.
    /// </summary>
    public void ReplaceTape(Tape tape, bool clearHistory)
    {
        _tape = tape;
        if (clearHistory)
        {
            _history.Clear();
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private void CommitEntry()
    {
        var value = TryParseEntry(out var parsed) ? parsed : 0m;
        var line = new TapeLine(_pending ?? Op.Start, value, _entryIsPercent, _entryLabel);
        _tape = _tape with { Lines = _tape.Lines.Add(line) };
        _entry = "";
        _entryLabel = "";
        _entryIsPercent = false;
    }

    /// <summary>Raised when a new action is recorded for undo (not for Undo or Redo themselves).</summary>
    public event EventHandler? ActionRecorded;

    /// <summary>Whether there is an action to step back.</summary>
    public bool CanUndo => _history.CanUndo;

    /// <summary>Whether there is an action to step forward again.</summary>
    public bool CanRedo => _history.CanRedo;

    private void Record(CalcState before)
    {
        _history.Record(before);
        ActionRecorded?.Invoke(this, EventArgs.Empty);
    }

    private void ApplyState(CalcState state)
    {
        _tape = state.Tape;
        _pending = state.Pending;
        _entry = state.Entry;
        _entryLabel = state.EntryLabel;
        _entryIsPercent = state.EntryIsPercent;
    }

    private bool TryParseEntry(out decimal value)
        => decimal.TryParse(_entry, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    private static int DigitCount(string entry)
    {
        var count = 0;
        foreach (var c in entry)
        {
            if (char.IsDigit(c))
            {
                count++;
            }
        }

        return count;
    }

    private static string OpSymbol(Op op) => op switch
    {
        Op.Add => "+",
        Op.Subtract => "−",
        Op.Multiply => "×",
        Op.Divide => "÷",
        _ => "",
    };
}
