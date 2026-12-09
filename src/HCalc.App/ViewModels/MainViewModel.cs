using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HCalc.App.Services;
using HCalc.Core;
using Uniform = HCalc.Core.UniformAmounts;

namespace HCalc.App.ViewModels;

/// <summary>Where the keyboard is: the calculator, a label box, a line editor or a panel.</summary>
public enum InputMode
{
    Calculator,
    DraftLabel,
    LineEditor,
    Panel,
}

/// <summary>
/// The window: the display, the tape and the keypad (§5). It drives the <see cref="CalcEngine"/>
/// and keeps the open tape saved through the <see cref="TapeSession"/>.
/// </summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly TapeSession _session;
    private NumberDisplay _numbers;
    private readonly TimeProvider _time;

    private CalcEngine _engine;
    private ImmutableList<string> _recentTapes = ImmutableList<string>.Empty;
    private int? _editingIndex;
    private bool _editingLabel;
    private string _editText = "";
    private bool _editHasError;
    private bool _draftLabelOpen;

    /// <summary>The number on the display (§9).</summary>
    [ObservableProperty]
    public partial string DisplayText { get; set; } = "0";

    /// <summary>The expression above the display, e.g. "610.5 +"; empty when nothing waits.</summary>
    [ObservableProperty]
    public partial string ExpressionText { get; set; } = "";

    /// <summary>The title of the open tape, or its date and time when it has none.</summary>
    [ObservableProperty]
    public partial string TapeTitle { get; set; } = "";

    /// <summary>The footer: the number of lines and the state of the save.</summary>
    [ObservableProperty]
    public partial string FooterText { get; set; } = "";

    /// <summary>The number of lines, e.g. "8 lines".</summary>
    [ObservableProperty]
    public partial string LineCountText { get; set; } = "0 lines";

    /// <summary>The state of the save: "Saved ✓" or "Not saved".</summary>
    [ObservableProperty]
    public partial string SaveStatusText { get; set; } = "Saved ✓";

    /// <summary>Where the keyboard is; the window only handles keys in Calculator mode.</summary>
    [ObservableProperty]
    public partial InputMode InputMode { get; set; } = InputMode.Calculator;

    /// <summary>True when the last tape was ended with C, so the next launch starts empty.</summary>
    [ObservableProperty]
    public partial bool EndedWithClear { get; set; }

    /// <summary>True while the title of the open tape is being edited (✎, F2).</summary>
    [ObservableProperty]
    public partial bool IsRenaming { get; set; }

    /// <summary>The text of the title editor: the title of the tape, or "" when it has none.</summary>
    [ObservableProperty]
    public partial string RenameText { get; set; } = "";

    /// <summary>Raised after the result was copied: the "Copied" notice (§10).</summary>
    public event EventHandler? ResultCopied;

    /// <summary>A message for the banner.</summary>
    public event EventHandler<string>? Notice;

    /// <summary>
    /// Creates the view model over an engine and the tape that is open, with the tapes that
    /// were used last (§8.6).
    /// </summary>
    public MainViewModel(CalcEngine engine, TapeSession session, NumberDisplay numbers, TimeProvider time,
        ImmutableList<string>? recentTapes = null)
    {
        _engine = engine;
        _session = session;
        _numbers = numbers;
        _time = time;
        _recentTapes = recentTapes ?? ImmutableList<string>.Empty;

        KeyCommand = new RelayCommand<string>(OnKey);

        _engine.StateChanged += OnEngineStateChanged;
        _engine.TapeCommitted += OnEngineTapeCommitted;
        _engine.ActionRecorded += OnEngineActionRecorded;
        _session.ExternalVersionAdopted += OnExternalVersionAdopted;

        Refresh();
    }

    /// <summary>The lines of the tape, the last one being the entry that is being typed.</summary>
    public ObservableCollection<TapeLineViewModel> Lines { get; } = [];

    /// <summary>The keys of the keypad: "0".."9", ".", "+", "-", "*", "/", "=", "%", "neg", "C", "CE", "back".</summary>
    public IRelayCommand<string> KeyCommand { get; }

    /// <summary>The tapes that were used last, the newest first (§8.6).</summary>
    public IReadOnlyList<string> RecentTapes => _recentTapes;

    /// <summary>Redraws the display, the tape and the footer.</summary>
    public void Refresh()
    {
        RebuildLines();
        DisplayText = ComputeDisplayText();
        ExpressionText = WithCurrency(_engine.ExpressionText);
        UpdateTitle();
        UpdateFooter();
        UpdateUndoRedo();
    }

    /// <summary>Tries again to save the tape when the last save did not make it (§8.1).</summary>
    public void RetryPendingSave()
    {
        if (!_session.HasPendingSave)
        {
            return;
        }

        _session.RetryPendingSave();
        UpdateFooter();
    }

    /// <summary>
    /// Shows the numbers the way the settings say (§9): the display, the tape and the saved
    /// tapes list are drawn again.
    /// </summary>
    public void ApplyNumbers(NumberDisplay numbers)
    {
        _numbers = numbers;
        Refresh();
    }

    /// <summary>The columns the tape lines show; the tape view works them out from its width.</summary>
    private TapeColumns _columns = TapeColumns.All;

    /// <summary>Shows or hides the name and running total columns of every line (§5).</summary>
    public void ApplyTapeColumns(TapeColumns columns)
    {
        if (columns == _columns)
        {
            return;
        }

        _columns = columns;
        foreach (var line in Lines)
        {
            ApplyColumns(line);
        }
    }

    private void ApplyColumns(TapeLineViewModel line)
    {
        line.HideName = !_columns.ShowName;
        line.ShowTotal = _columns.ShowTotal;
    }

    /// <summary>
    /// Takes the version on disk over when the file was changed outside HCalc (§8.4). The
    /// entry that is being typed stays on the display; the undo history starts over, so undo
    /// can never step back across someone else's edit. True when the tape was reloaded.
    /// </summary>
    public bool ReloadFromDisk()
    {
        if (!_session.ReloadIfChangedOnDisk())
        {
            return false;
        }

        // an open editor belongs to the old version of the tape: it is closed, not carried
        // over, so a commit cannot land on the wrong line
        if (_editingIndex is not null)
        {
            CancelEdit();
        }

        _engine.ReplaceTape(_session.Current.Tape, clearHistory: true);
        RebuildLines();
        UpdateTitle();
        UpdateFooter();
        return true;
    }

    /// <summary>
    /// Moves to another tapes folder (§8.1): the old tape stays where it is, a fresh tape is
    /// started in the new folder and the recent tapes outside the new folder are dropped.
    /// </summary>
    public void SwitchTapesFolder(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder)
            || string.Equals(_session.Store.Folder, folder, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var empty = Tape.Empty(_time.GetLocalNow().LocalDateTime);
        _session.SwitchFolder(new TapeStore(folder, _time), empty);

        // the quick switch (§8.6) only reaches tapes of the folder it works on
        _recentTapes = _recentTapes.RemoveAll(p => !IsInFolder(p, folder));

        // the fresh tape is a new document: the draft of the old one belongs to the old folder
        _endedTapes.Clear();
        SwapEngine(new CalcEngine(_time));
        Refresh();
    }

    /// <summary>True when a path points into the given folder.</summary>
    private static bool IsInFolder(string path, string folder)
    {
        try
        {
            return string.Equals(
                Path.GetDirectoryName(Path.GetFullPath(path)),
                Path.GetFullPath(folder),
                StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            // a path that cannot be read is not in the folder either way
            return false;
        }
    }

    /// <summary>The state to write to disk when the app closes (§8.4).</summary>
    public SessionState BuildSessionState() => new(
        _session.Current.Path,
        _engine.Pending,
        _engine.Entry,
        _engine.EntryLabel,
        _engine.EntryIsPercent,
        EndedWithClear,
        _recentTapes);

    private void OnKey(string? key)
    {
        // an operator or "=" clicked on the keypad while the note is open finishes the line
        // the same way as the keyboard does, tidying the note first (§7.3)
        if (_draftLabelOpen && key is "+" or "-" or "*" or "/" or "=")
        {
            CommitDraftLabel(key);
            return;
        }

        switch (key)
        {
            case "C":
                EndTape();
                break;

            case "CE":
                _engine.ClearEntry();
                break;

            case "back":
                _engine.Backspace();
                break;

            case "neg":
                _engine.Negate();
                break;

            case "%":
                _engine.Percent();
                break;

            case "=":
                _engine.Equals();
                break;

            case ".":
                _engine.DecimalPoint();
                break;

            case "00":
                _engine.DoubleZero();
                break;

            case "+":
                _engine.Operator(Op.Add);
                break;

            case "-":
                _engine.Operator(Op.Subtract);
                break;

            case "*":
                _engine.Operator(Op.Multiply);
                break;

            case "/":
                _engine.Operator(Op.Divide);
                break;

            case "label":
                BeginDraftLabel();
                break;

            case "delete-last":
                DeleteLine(_engine.Tape.Lines.Count - 1);
                break;

            case "undo":
                Undo();
                break;

            case "redo":
                Redo();
                break;

            default:
                if (key is { Length: 1 } && key[0] is >= '0' and <= '9')
                {
                    _engine.Digit(key[0]);
                }

                break;
        }
    }

    // ---- editing the lines of the tape (§7.4) ----

    /// <summary>The line that is being edited, or null when no editor is open.</summary>
    public int? EditingIndex => _editingIndex;

    /// <summary>True while a text editor is open on a line.</summary>
    public bool IsEditing => _editingIndex is not null;

    /// <summary>True while the label of the line being typed is being edited (Tab).</summary>
    public bool IsDraftLabelOpen => _draftLabelOpen;

    /// <summary>Opens the editor for the value of a line.</summary>
    public void BeginEditValue(int index)
    {
        if (index < 0 || index >= _engine.Tape.Lines.Count)
        {
            return;
        }

        var line = _engine.Tape.Lines[index];
        _editingIndex = index;
        _editingLabel = false;
        _editText = line.IsInvalid
            ? line.InvalidText ?? ""
            : line.Value.ToString(CultureInfo.InvariantCulture);
        _editHasError = false;
        InputMode = InputMode.LineEditor;
        ApplyEditState();
    }

    /// <summary>Opens the editor for the label of a line.</summary>
    public void BeginEditLabel(int index)
    {
        if (index < 0 || index >= _engine.Tape.Lines.Count)
        {
            return;
        }

        _editingIndex = index;
        _editingLabel = true;
        _editText = _engine.Tape.Lines[index].Label;
        _editHasError = false;
        InputMode = InputMode.LineEditor;
        ApplyEditState();
    }

    /// <summary>Whether the note editor of this line is open.</summary>
    public bool IsEditingLabelOf(int index) => _editingLabel && _editingIndex == index;

    /// <summary>Whether the amount editor of this line is open.</summary>
    public bool IsEditingValueOf(int index) => !_editingLabel && _editingIndex == index;

    /// <summary>Closes the editor without changing anything.</summary>
    public void CancelEdit()
    {
        _editingIndex = null;
        _editingLabel = false;
        _editText = "";
        _editHasError = false;
        InputMode = InputMode.Calculator;
        ApplyEditState();
    }

    /// <summary>
    /// Takes over the text of the open editor: a value, a label or the raw text of a bad line.
    /// A number that cannot be read keeps the editor open with a red border.
    /// </summary>
    public void CommitEdit(string text)
    {
        if (_editingIndex is not { } index)
        {
            return;
        }

        if (_engine.Tape.Lines[index].IsInvalid)
        {
            FixInvalid(index, text);
            return;
        }

        if (_editingLabel)
        {
            EditLabel(index, text);
            return;
        }

        EditValue(index, text);
    }

    /// <summary>Gives a line a new value.</summary>
    public void EditValue(int index, string text)
    {
        if (index < 0 || index >= _engine.Tape.Lines.Count)
        {
            return;
        }

        var raw = (text ?? "").Trim();
        var isPercent = raw.EndsWith("%");
        if (isPercent)
        {
            raw = raw[..^1].Trim();
        }

        if (!decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var value))
        {
            _editHasError = true;
            ApplyEditState();
            return;
        }

        var line = _engine.Tape.Lines[index];
        _engine.Edit(tape => TapeEditor.Replace(tape, index, line with { Value = value, IsPercent = isPercent }));
        CancelEdit();
    }

    /// <summary>Gives a line a new operator.</summary>
    public void EditOp(int index, Op op)
    {
        if (index < 0 || index >= _engine.Tape.Lines.Count)
        {
            return;
        }

        var line = _engine.Tape.Lines[index];
        _engine.Edit(tape => TapeEditor.Replace(tape, index, line with { Op = op }));
    }

    /// <summary>Gives a line a new label; a label is at most 100 characters long.</summary>
    public void EditLabel(int index, string label)
    {
        if (index < 0 || index >= _engine.Tape.Lines.Count)
        {
            return;
        }

        var text = NoteText.Tidy(label);
        if (text.Length > CalcEngine.MaxLabelLength)
        {
            text = text[..CalcEngine.MaxLabelLength];
        }

        var line = _engine.Tape.Lines[index];
        _engine.Edit(tape => TapeEditor.Replace(tape, index, line with { Label = text }));
        CancelEdit();
    }

    /// <summary>Inserts a line with the value 0 and opens its editor.</summary>
    public void InsertEntry(int index)
    {
        var at = Math.Clamp(index, 0, _engine.Tape.Lines.Count);
        _engine.Edit(tape => TapeEditor.Insert(tape, at, new TapeLine(Op.Add, 0)));
        BeginEditValue(at);
    }

    /// <summary>Inserts a total line.</summary>
    public void InsertTotal(int index)
    {
        var at = Math.Clamp(index, 0, _engine.Tape.Lines.Count);
        _engine.Edit(tape => TapeEditor.Insert(tape, at, new TapeLine(Op.Total, 0)));
    }

    /// <summary>Removes a line.</summary>
    public void DeleteLine(int index)
    {
        if (index < 0 || index >= _engine.Tape.Lines.Count)
        {
            return;
        }

        _engine.Edit(tape => TapeEditor.Delete(tape, index));
        CancelEdit();
    }

    /// <summary>
    /// Replaces a line that could not be read with the text the owner typed. When the text
    /// still cannot be read, the editor stays open with a red border.
    /// </summary>
    public void FixInvalid(int index, string text)
    {
        if (index < 0 || index >= _engine.Tape.Lines.Count)
        {
            return;
        }

        var line = TapeFile.ParseLine(text ?? "");
        if (line.IsInvalid)
        {
            _editHasError = true;
            ApplyEditState();
            return;
        }

        _engine.Edit(tape => TapeEditor.Replace(tape, index, line));
        CancelEdit();
    }

    /// <summary>
    /// Steps back one action. With nothing left to undo on this tape, goes back to the tape
    /// C ended, as it was left (§7.4).
    /// </summary>
    public void Undo()
    {
        if (_engine.CanUndo)
        {
            _engine.Undo();
        }
        else if (_endedTapes.Undo((_engine, _session.Current)) is var (engine, document))
        {
            SwitchTo(engine, document, endedWithClear: false);
        }

        CancelEdit();
        UpdateUndoRedo();
    }

    /// <summary>Steps forward one action; after the last one, ends the tape again if Undo brought it back.</summary>
    public void Redo()
    {
        if (_engine.CanRedo)
        {
            _engine.Redo();
        }
        else if (_endedTapes.Redo((_engine, _session.Current)) is var (engine, document))
        {
            SwitchTo(engine, document, endedWithClear: document.Path is null);
        }

        CancelEdit();
        UpdateUndoRedo();
    }

    /// <summary>The tapes C ended in this run, with their undo history and the entry that was being typed.</summary>
    private readonly UndoStack<(CalcEngine Engine, TapeDocument Document)> _endedTapes = new();

    /// <summary>Whether ↶ has something to undo.</summary>
    [ObservableProperty]
    public partial bool CanUndo { get; set; }

    /// <summary>Whether ↷ has something to redo.</summary>
    [ObservableProperty]
    public partial bool CanRedo { get; set; }

    private void UpdateUndoRedo()
    {
        CanUndo = _engine.CanUndo || _endedTapes.CanUndo;
        CanRedo = _engine.CanRedo || _endedTapes.CanRedo;
    }

    /// <summary>
    /// C: ends the tape (it is already saved) and starts a fresh one (§7). The tape that was
    /// left is kept, so Undo can bring it back; an empty one is not worth keeping.
    /// </summary>
    private void EndTape()
    {
        var leaving = (_engine, _session.Current);
        var hadSomething = _engine.Tape.Lines.Count > 0 || _engine.Entry.Length > 0;

        var fresh = new CalcEngine(_time);
        _session.StartNew(fresh.Tape);
        SwapEngine(fresh);
        if (hadSomething)
        {
            _endedTapes.Record(leaving);
        }

        EndedWithClear = true;
        UpdateUndoRedo();
    }

    private void SwitchTo(CalcEngine engine, TapeDocument document, bool endedWithClear)
    {
        _session.Resume(document);
        SwapEngine(engine);
        EndedWithClear = endedWithClear;
    }

    private void OnEngineActionRecorded(object? sender, EventArgs e) => _endedTapes.ClearRedo();

    /// <summary>The value of a line as it goes to the clipboard.</summary>
    public string CopyLineValue(int index)
    {
        if (index < 0 || index >= _engine.Tape.Lines.Count)
        {
            return "";
        }

        var line = _engine.Tape.Lines[index];
        return line.IsInvalid ? "" : NumberFormatter.FormatForCopy(line.Value, _numbers);
    }

    /// <summary>The tape as text, without the header lines (§10).</summary>
    public string CopyWholeTape() => TapeFile.WriteLinesOnly(_engine.Tape);

    // ---- copy, paste, rename and the saved tapes (§8.5, §8.6, §10) ----

    /// <summary>
    /// Copies the result as a plain number (§10). Nothing is copied while the display
    /// shows an error.
    /// </summary>
    public void CopyResult()
    {
        var value = _engine.DisplayValue;
        if (value is null)
        {
            return;
        }

        ClipboardHelper.Copy(NumberFormatter.FormatForCopy(value.Value, _numbers));
        ResultCopied?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Pastes numbers: one becomes the entry, several become lines (§10).</summary>
    public void PasteFromClipboard(string text)
    {
        var values = PasteParser.Parse(text ?? "");
        if (values.Count == 0)
        {
            return;
        }

        _engine.Paste(values);
    }

    /// <summary>
    /// Opens a saved tape (§8.5). The reopened tape behaves like an adding machine: the
    /// pending operator is <c>+</c> (§8.7). The entry that was being typed is not part of
    /// the old tape, so it is not carried over.
    /// </summary>
    public void OpenTape(string path)
    {
        if (_session.HasPendingSave)
        {
            // a tape that could not be saved is not dropped when another one is opened (§8.1)
            _session.RetryPendingSave();
        }

        if (!_session.Open(path))
        {
            Notice?.Invoke(this, "That tape could not be opened. It may have been moved or deleted.");
            return;
        }

        _recentTapes = RecentList.Touch(_recentTapes, path);
        EndedWithClear = false;
        _endedTapes.Clear();
        SwapEngine(CalcEngine.ForReopened(_time, _session.Current.Tape));
    }

    /// <summary>Gives the open tape a new title and renames its file (§8.2).</summary>
    public void RenameCurrent(string? title)
    {
        var oldPath = _session.Current.Path;
        _session.Rename(title);
        var newPath = _session.Current.Path;

        // a renamed tape is found under its new name
        if (oldPath is not null && !string.Equals(oldPath, newPath, StringComparison.OrdinalIgnoreCase))
        {
            _recentTapes = _recentTapes.Remove(oldPath);
        }

        TouchRecent(newPath);

        _engine.ReplaceTape(_session.Current.Tape, clearHistory: false);
        IsRenaming = false;
        if (InputMode != InputMode.Panel)
        {
            InputMode = InputMode.Calculator;
        }

        Refresh();
    }

    /// <summary>Renames a saved tape that is not the one that is open.</summary>
    public void RenameTapeFile(string path, string? title)
    {
        if (string.Equals(_session.Current.Path, path, StringComparison.OrdinalIgnoreCase))
        {
            RenameCurrent(title);
            return;
        }

        var document = _session.Store.Load(path);
        if (document is null)
        {
            Notice?.Invoke(this, "That tape could not be opened. It may have been moved or deleted.");
            return;
        }

        try
        {
            _session.Store.Rename(document, title);
            _recentTapes = _recentTapes.RemoveAll(
                p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        }
        catch (IOException)
        {
            Notice?.Invoke(this, "The tape could not be renamed. Its folder may not be writable.");
        }
        catch (UnauthorizedAccessException)
        {
            Notice?.Invoke(this, "The tape could not be renamed. Its folder may not be writable.");
        }
    }

    /// <summary>The title of a saved tape, or null when it has none (§8.2).</summary>
    public string? TapeTitleOf(string path) => _session.Store.Load(path)?.Tape.Title;

    /// <summary>The tapes of the folder as the saved tapes list shows them (§8.5).</summary>
    public IReadOnlyList<SavedTapeItem> GetSavedTapeItems()
        => [.. _session.Store.List().Select(s => SavedTapeItem.For(s, _numbers))];

    // ---- the title editor (✎, F2) ----

    /// <summary>Opens the inline title editor of the open tape.</summary>
    public void BeginRename()
    {
        if (InputMode != InputMode.Calculator)
        {
            return;
        }

        RenameText = _engine.Tape.Title ?? "";
        IsRenaming = true;
        InputMode = InputMode.LineEditor;
    }

    /// <summary>Closes the title editor without renaming anything.</summary>
    public void CancelRename()
    {
        if (!IsRenaming)
        {
            return;
        }

        IsRenaming = false;
        InputMode = InputMode.Calculator;
    }

    /// <summary>
    /// Takes the engine of another tape over: every editor belongs to the old tape and
    /// closes, and the undo history starts over (§7.4).
    /// </summary>
    private void SwapEngine(CalcEngine engine)
    {
        _engine.StateChanged -= OnEngineStateChanged;
        _engine.TapeCommitted -= OnEngineTapeCommitted;
        _engine.ActionRecorded -= OnEngineActionRecorded;

        _engine = engine;
        _engine.StateChanged += OnEngineStateChanged;
        _engine.TapeCommitted += OnEngineTapeCommitted;
        _engine.ActionRecorded += OnEngineActionRecorded;

        _editingIndex = null;
        _editingLabel = false;
        _editText = "";
        _editHasError = false;
        _draftLabelOpen = false;
        IsRenaming = false;
        InputMode = InputMode.Calculator;

        Refresh();
    }

    /// <summary>Puts a tape at the front of the recently used tapes (§8.6).</summary>
    private void TouchRecent(string? path)
    {
        if (!string.IsNullOrEmpty(path))
        {
            _recentTapes = RecentList.Touch(_recentTapes, path);
        }
    }

    // ---- the label of the line that is being typed (§7.3) ----

    /// <summary>
    /// Opens the label of the line that is being typed (Tab), before or after its amount:
    /// a note can be spoken first and the amount typed after it (§7.3).
    /// </summary>
    public void BeginDraftLabel()
    {
        _draftLabelOpen = true;
        UpdateDraftLineText();
        InputMode = InputMode.DraftLabel;
        ApplyEditState();
    }

    /// <summary>
    /// Goes back from the label to the amount without finishing the line (Tab again). The
    /// label stays; Esc (<paramref name="keep"/> false) drops it.
    /// </summary>
    public void LeaveDraftLabel(bool keep)
    {
        _engine.EntryLabel = keep ? NoteText.Tidy(_engine.EntryLabel) : "";
        _draftLabelOpen = false;
        UpdateDraftLineText();
        InputMode = InputMode.Calculator;
        ApplyEditState();
    }

    /// <summary>Takes over the label of the line that is being typed.</summary>
    public void SetDraftLabel(string text) => _engine.EntryLabel = text ?? "";

    /// <summary>
    /// Commits the line that is being typed: Enter and the operator keys finish it (§7.3).
    /// </summary>
    public void CommitDraftLabel(string key)
    {
        // a note spoken before its amount: there is no line to finish yet, so back to the amount
        if (_engine.Entry.Length == 0)
        {
            LeaveDraftLabel(keep: true);
            return;
        }

        _engine.EntryLabel = NoteText.Tidy(_engine.EntryLabel);
        _draftLabelOpen = false;
        InputMode = InputMode.Calculator;

        switch (key)
        {
            case "+":
                _engine.Operator(Op.Add);
                break;

            case "-":
                _engine.Operator(Op.Subtract);
                break;

            case "*":
                _engine.Operator(Op.Multiply);
                break;

            case "/":
                _engine.Operator(Op.Divide);
                break;

            default:
                _engine.Equals();
                break;
        }
    }

    /// <summary>Leaves the label without committing the line.</summary>
    public void CancelDraftLabel()
    {
        _draftLabelOpen = false;
        InputMode = InputMode.Calculator;
        ApplyEditState();
    }

    /// <summary>
    /// Marks the line that is being edited. The lines are rebuilt on every change, so the
    /// markers have to be put back on the new lines.
    /// </summary>
    private void ApplyEditState()
    {
        foreach (var line in Lines)
        {
            var editing = _editingIndex == line.Index;
            line.IsEditingValue = editing && !_editingLabel && !line.IsInvalid;
            line.IsEditingLabel = editing && _editingLabel;
            line.IsEditingInvalid = editing && line.IsInvalid;
            line.IsDraftLabelOpen = _draftLabelOpen && line.IsInProgress;
            line.EditText = _editText;
            line.EditHasError = _editHasError;
        }
    }

    private void OnEngineStateChanged(object? sender, EventArgs e)
    {
        // every key: only the display and the line being typed change
        DisplayText = ComputeDisplayText();
        ExpressionText = WithCurrency(_engine.ExpressionText);
        UpdateDraftLine();
        UpdateUndoRedo();
    }

    private void OnEngineTapeCommitted(object? sender, EventArgs e)
    {
        EndedWithClear = false;
        _session.Commit(_engine.Tape);

        // the tape that was just saved is the most recently used one: a tape that was
        // never opened (only typed into) still has to be reachable with Ctrl+Tab (§8.6)
        TouchRecent(_session.Current.Path);

        RebuildLines();
        UpdateTitle();
        UpdateFooter();
    }

    private void OnExternalVersionAdopted(object? sender, Tape tape)
    {
        _engine.ReplaceTape(tape, clearHistory: true);
        RebuildLines();
        UpdateTitle();
        UpdateFooter();
        UpdateUndoRedo();
    }

    /// <summary>The number settings without the currency symbol: a percent is not an amount.</summary>
    private NumberDisplay PlainNumbers => _numbers with { ShowCurrency = false };

    /// <summary>Puts the currency symbol in front of the number of the expression line ("₹610.5 +").</summary>
    private string WithCurrency(string expression)
    {
        if (expression.Length == 0 || _numbers.Prefix.Length == 0 || expression[0] == ' ')
        {
            return expression;
        }

        return expression[0] == '-' ? "-" + _numbers.Prefix + expression[1..] : _numbers.Prefix + expression;
    }

    private string ComputeDisplayText()
    {
        var value = _engine.DisplayValue;

        if (value is null)
        {
            return _engine.DisplayError == CalcError.DivideByZero ? "Cannot divide by zero" : "Error";
        }

        // a percent entry shows the value it stands for, everything else the number itself
        if (_engine.Entry.Length > 0 && !_engine.EntryIsPercent)
        {
            return NumberFormatter.FormatEntry(_engine.Entry, _numbers);
        }

        return NumberFormatter.Format(value, _numbers);
    }

    private void RebuildLines()
    {
        var results = Evaluator.Evaluate(_engine.Tape.Lines);

        Lines.Clear();
        for (var i = 0; i < _engine.Tape.Lines.Count; i++)
        {
            Lines.Add(BuildLine(_engine.Tape.Lines[i], results[i], i));
        }

        UpdateDraftLine();
        ApplyEditState();
    }

    private TapeLineViewModel BuildLine(TapeLine line, LineResult result, int index)
    {
        var viewModel = new TapeLineViewModel { Index = index };
        ApplyColumns(viewModel);

        if (line.IsInvalid)
        {
            viewModel.OpText = "";
            viewModel.RawValueText = line.InvalidText ?? "";
            viewModel.IsInvalid = true;
            viewModel.RawTotalText = NumberFormatter.ErrorText;
            return viewModel;
        }

        viewModel.OpText = OpSymbol(line.Op);
        viewModel.IsTotal = line.Op == Op.Total;
        viewModel.Label = line.Label;

        var total = result.IsError ? null : result.RunningTotal;
        if (line.Op == Op.Total)
        {
            viewModel.RawValueText = total is null
                ? NumberFormatter.ErrorText
                : NumberFormatter.Format(total, _numbers);
            viewModel.Amount = total;
            return viewModel;
        }

        viewModel.RawValueText = line.IsPercent
            ? NumberFormatter.Format(line.Value, PlainNumbers) + "%"
            : NumberFormatter.Format(line.Value, _numbers);
        viewModel.Amount = line.IsPercent ? null : line.Value;
        viewModel.RawTotalText = total is null
            ? NumberFormatter.ErrorText
            : NumberFormatter.Format(total, _numbers);
        viewModel.TotalAmount = total;
        return viewModel;
    }

    /// <summary>
    /// The line of the entry that is being typed. It is not on the tape yet (§8.4): it is
    /// only written when it is committed.
    /// </summary>
    private void UpdateDraftLine()
    {
        UpdateDraftLineText();
        AlignColumns();
    }

    /// <summary>
    /// Right-aligns the values and the running totals with their decimal points in one
    /// column (§7.5): the amounts read down the tape like a ledger.
    /// A line that could not be read keeps its raw text.
    /// </summary>
    private void AlignColumns()
    {
        HasDecimals = Uniform.HasDecimals(Lines.SelectMany(l => new[] { l.Amount, l.TotalAmount }), _numbers);

        // the ".00" button (§7.5): the amounts of each column in one
        // shape; the draft, percents and errors keep their own text (their Amount is null)
        var uniform = UniformAmounts && HasDecimals;
        var values = uniform ? Uniform.Format([.. Lines.Select(l => l.Amount)], _numbers, _uniformLeadingZeros) : null;
        var totals = uniform ? Uniform.Format([.. Lines.Select(l => l.TotalAmount)], _numbers, _uniformLeadingZeros) : null;
        for (var i = 0; i < Lines.Count; i++)
        {
            Lines[i].ValueText = values?[i] ?? Lines[i].RawValueText;
            Lines[i].RunningTotalText = totals?[i] ?? Lines[i].RawTotalText;
        }

        var readable = Lines.Where(l => !l.IsInvalid).ToList();
        var valuePads = DecimalAlign.PadWidths([.. readable.Select(l => l.ValueText)]);
        var totalPads = DecimalAlign.PadWidths([.. readable.Select(l => l.RunningTotalText)]);
        for (var i = 0; i < readable.Count; i++)
        {
            readable[i].ValuePad = new string('0', valuePads[i]);
            readable[i].TotalPad = new string('0', totalPads[i]);
        }

        foreach (var line in Lines.Where(l => l.IsInvalid))
        {
            line.ValuePad = "";
            line.TotalPad = "";
        }

        FitColumnWidths();
    }

    /// <summary>The fewest characters a number column is wide: room to edit a short number.</summary>
    private const int MinColumnChars = 6;

    private double _valueCharWidth = 8;
    private double _totalCharWidth = 7.4;

    /// <summary>The width of the value column, as wide as the widest value on the tape (§7.5).</summary>
    [ObservableProperty]
    public partial double ValueColumnWidth { get; set; } = 92;

    /// <summary>The width of the running total column, as wide as the widest running total.</summary>
    [ObservableProperty]
    public partial double TotalColumnWidth { get; set; } = 92;

    /// <summary>
    /// The width of one character of the tape's number font, in the value column and in the
    /// smaller running total column: the view measures them at the tape text size.
    /// </summary>
    public void SetTapeCharWidths(double value, double total)
    {
        if (value <= 0 || total <= 0 || (value == _valueCharWidth && total == _totalCharWidth))
        {
            return;
        }

        _valueCharWidth = value;
        _totalCharWidth = total;
        FitColumnWidths();
    }

    /// <summary>
    /// Makes the value and running total columns as wide as their widest number (§7.5), so
    /// small amounts leave room for the names. The number font is monospaced: the widest
    /// number is the one with the most characters, its alignment padding included. Half a
    /// character more leaves room for a currency symbol drawn by another font.
    /// </summary>
    private void FitColumnWidths()
    {
        var readable = Lines.Where(l => !l.IsInvalid).ToList();
        var valueChars = readable.Select(l => l.ValueText.Length + l.ValuePad.Length).DefaultIfEmpty(0).Max();
        var totalChars = readable.Select(l => l.RunningTotalText.Length + l.TotalPad.Length).DefaultIfEmpty(0).Max();

        ValueColumnWidth = Math.Ceiling((Math.Max(valueChars, MinColumnChars) + 0.5) * _valueCharWidth);
        TotalColumnWidth = Math.Ceiling((Math.Max(totalChars, MinColumnChars) + 0.5) * _totalCharWidth);
        foreach (var line in Lines)
        {
            line.ValueWidth = ValueColumnWidth;
            line.TotalWidth = TotalColumnWidth;
        }

        // the note the name column has to hold for the tape not to count as narrow (§5);
        // longer notes are cut, as they would be anyway
        var longest = Lines.Select(l => l.Label).MaxBy(l => l.Length) ?? "";
        LongestNote = longest.Length > MaxFittedNoteChars ? longest[..MaxFittedNoteChars] : longest;
    }

    /// <summary>The most characters of a note the tape makes room for before it counts as narrow.</summary>
    private const int MaxFittedNoteChars = 20;

    /// <summary>The longest note on the tape, cut at 20 characters: the view measures it (§5).</summary>
    [ObservableProperty]
    public partial string LongestNote { get; set; } = "";

    private bool _uniformLeadingZeros = true;

    /// <summary>Whether the ".00" button shows the amounts uniform (§7.5).</summary>
    [ObservableProperty]
    public partial bool UniformAmounts { get; set; }

    /// <summary>Whether some amount on the tape has decimals: only then is the ".00" button shown.</summary>
    [ObservableProperty]
    public partial bool HasDecimals { get; set; }

    partial void OnUniformAmountsChanged(bool value) => AlignColumns();

    /// <summary>Whether uniform amounts pad their whole digits with zeros (045.00); a setting.</summary>
    public void ApplyUniformLeadingZeros(bool on)
    {
        _uniformLeadingZeros = on;
        AlignColumns();
    }

    private void UpdateDraftLineText()
    {
        var entry = _engine.Entry;
        var isDraft = Lines.Count > 0 && Lines[^1].IsInProgress;

        // the line being typed shows from its first digit, or from its note when that comes first
        if (entry.Length == 0 && !_draftLabelOpen && _engine.EntryLabel.Length == 0)
        {
            if (isDraft)
            {
                Lines.RemoveAt(Lines.Count - 1);
            }

            return;
        }

        if (!isDraft)
        {
            var added = new TapeLineViewModel { Index = _engine.Tape.Lines.Count };
            ApplyColumns(added);
            Lines.Add(added);
            isDraft = true;
        }

        var draft = Lines[^1];
        draft.OpText = OpSymbol(_engine.Pending ?? Op.Start);
        draft.RawValueText = entry.Length == 0 ? ""
            : _engine.EntryIsPercent
            ? NumberFormatter.FormatEntry(entry, PlainNumbers) + "%"
            : NumberFormatter.FormatEntry(entry, _numbers);
        draft.Label = _engine.EntryLabel;
        draft.RawTotalText = "";
        draft.IsTotal = false;
        draft.IsInvalid = false;
        draft.IsInProgress = true;
    }

    private void UpdateTitle()
    {
        var path = _session.Current.Path;

        TapeTitle = path is null
            ? _engine.Tape.Created.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
            : TapeNaming.DisplayName(_engine.Tape, path);
    }

    private void UpdateFooter()
    {
        // the lines of the tape only: the entry being typed is not a line yet (§8.4)
        var count = _engine.Tape.Lines.Count;
        LineCountText = count == 1 ? "1 line" : $"{count} lines";
        SaveStatusText = _session.HasPendingSave ? "Not saved" : "Saved ✓";
        FooterText = $"{LineCountText} · {SaveStatusText}";
    }

    private static string OpSymbol(Op op) => op switch
    {
        Op.Add => "+",
        Op.Subtract => "−",
        Op.Multiply => "×",
        Op.Divide => "÷",
        Op.Total => "=",
        _ => "",
    };
}
