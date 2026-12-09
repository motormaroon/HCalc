using CommunityToolkit.Mvvm.ComponentModel;

namespace HCalc.App.ViewModels;

/// <summary>One line of the tape as the interface shows it (§7.1).</summary>
public sealed partial class TapeLineViewModel : ObservableObject
{
    /// <summary>The operator of the line: "", "+", "−", "×", "÷" or "=".</summary>
    [ObservableProperty]
    public partial string OpText { get; set; } = "";

    /// <summary>The value of the line, or the total of a "=" line.</summary>
    [ObservableProperty]
    public partial string ValueText { get; set; } = "";

    /// <summary>The label of the line (§7.3).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowNoteHint))]
    public partial string Label { get; set; } = "";

    /// <summary>The running total of the line; empty for a "=" line.</summary>
    [ObservableProperty]
    public partial string RunningTotalText { get; set; } = "";

    /// <summary>Invisible digits after the value that line its decimal point up with the column's.</summary>
    [ObservableProperty]
    public partial string ValuePad { get; set; } = "";

    /// <summary>Invisible digits after the running total that line its decimal point up.</summary>
    [ObservableProperty]
    public partial string TotalPad { get; set; } = "";

    /// <summary>The width of the value column: as wide as the widest value on the tape (§7.5).</summary>
    [ObservableProperty]
    public partial double ValueWidth { get; set; } = 92;

    /// <summary>The width of the running total column: as wide as the widest running total.</summary>
    [ObservableProperty]
    public partial double TotalWidth { get; set; } = 92;

    /// <summary>The value as formatted, before the column is aligned (ValueText is what is shown).</summary>
    public string RawValueText { get; set; } = "";

    /// <summary>The running total as formatted, before the column is aligned.</summary>
    public string RawTotalText { get; set; } = "";

    /// <summary>The value as an amount the ".00" button makes uniform; null for a percent, an error or an unreadable line.</summary>
    public decimal? Amount { get; set; }

    /// <summary>The running total as an amount the ".00" button makes uniform; null when there is none.</summary>
    public decimal? TotalAmount { get; set; }

    /// <summary>True for a "=" line.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowItemNote))]
    [NotifyPropertyChangedFor(nameof(ShowTotalNote))]
    public partial bool IsTotal { get; set; }

    /// <summary>True when the line could not be read from the file.</summary>
    [ObservableProperty]
    public partial bool IsInvalid { get; set; }

    /// <summary>True for the line that is being typed and is not committed yet.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowNoteHint))]
    public partial bool IsInProgress { get; set; }

    /// <summary>The place of the line in the tape.</summary>
    [ObservableProperty]
    public partial int Index { get; set; }

    /// <summary>True while the value of the line is being edited.</summary>
    [ObservableProperty]
    public partial bool IsEditingValue { get; set; }

    /// <summary>True while the label of the line is being edited.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowName))]
    [NotifyPropertyChangedFor(nameof(ShowItemNote))]
    [NotifyPropertyChangedFor(nameof(ShowTotalNote))]
    public partial bool IsEditingLabel { get; set; }

    /// <summary>True while the raw text of an invalid line is being edited.</summary>
    [ObservableProperty]
    public partial bool IsEditingInvalid { get; set; }

    /// <summary>True while the label of the line that is being typed is being edited (Tab).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowName))]
    [NotifyPropertyChangedFor(nameof(ShowNoteHint))]
    public partial bool IsDraftLabelOpen { get; set; }

    /// <summary>The text of the editor that is open.</summary>
    [ObservableProperty]
    public partial string EditText { get; set; } = "";

    /// <summary>True when the text of the editor cannot be read (a red border).</summary>
    [ObservableProperty]
    public partial bool EditHasError { get; set; }

    /// <summary>True when a narrow tape hides the name column (§5).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowName))]
    public partial bool HideName { get; set; }

    /// <summary>False when a narrow tape hides the running total column.</summary>
    [ObservableProperty]
    public partial bool ShowTotal { get; set; } = true;

    /// <summary>The name column is shown unless hidden, and always while the name is being edited or typed.</summary>
    public bool ShowName => !HideName || IsEditingLabel || IsDraftLabelOpen;

    /// <summary>The note of an entry: small and secondary.</summary>
    public bool ShowItemNote => !IsTotal && !IsEditingLabel;

    /// <summary>
    /// The note of a total: bold and in the accent colour, so an entry's name put on a total
    /// by mistake stands out (§7.5).
    /// </summary>
    public bool ShowTotalNote => IsTotal && !IsEditingLabel;

    /// <summary>
    /// The line being typed has no note yet: it says how to add one, "Tab: note" (§7.3).
    /// </summary>
    public bool ShowNoteHint => IsInProgress && !IsDraftLabelOpen && Label.Length == 0;

    /// <summary>True for the first line only: only it can be a start value.</summary>
    public bool CanBeStartValue => Index == 0;
}
