namespace HCalc.Core;

/// <summary>A keyboard shortcut and what it does (§11).</summary>
/// <param name="Keys">The keys, as markdown: <c>`0–9`</c> is code in the tables.</param>
/// <param name="Action">What the keys do.</param>
public sealed record KeyboardShortcut(string Keys, string Action)
{
    /// <summary>The keys as plain text, for the settings window.</summary>
    public string KeysText => Keys.Replace("`", "", StringComparison.Ordinal);

    /// <summary>The row of the markdown tables in the README and the design (§11).</summary>
    public string MarkdownRow => $"| {Keys} | {Action} |";
}

/// <summary>
/// Every keyboard shortcut of HCalc, in the order they are listed (§11). The settings window
/// shows this list; the tables in README.md and docs/design.md must match it, which a test checks.
/// </summary>
public static class KeyboardShortcuts
{
    public static IReadOnlyList<KeyboardShortcut> All { get; } =
    [
        new("`0–9`, `.` (and numpad)", "Entry"),
        new("`+ - * /` (and numpad)", "Operators"),
        new("Enter, `=`", "Total"),
        new("Esc", "C (new tape)"),
        new("Delete", "CE"),
        new("Ctrl+Delete", "Delete the open line, or else the last line"),
        new("Backspace", "Delete last digit"),
        new("`%`", "Percent"),
        new("F9", "±"),
        new("Tab", "Note of the line being typed (again: back to the amount)"),
        new("Ctrl+C / Ctrl+V", "Copy result / paste numbers"),
        new("Ctrl+Z / Ctrl+Y", "Undo / redo"),
        new("Ctrl+N", "New tape (same as C)"),
        new("Ctrl+O", "Saved tapes list"),
        new("F2", "Rename tape"),
        new("Ctrl+T", "Pin / unpin"),
        new("Ctrl+L", "Collapse / expand tape"),
        new("Ctrl+Tab", "Quick switch tapes"),
        new("Ctrl + / Ctrl − / Ctrl 0", "Tape text size (bigger / smaller / 100 %)"),
        new("Ctrl+,", "Settings (open / close)"),
        new("F1", "These shortcuts (in Settings)"),
    ];
}
