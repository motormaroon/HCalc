using System.Collections.Immutable;

namespace HCalc.Core;

/// <summary>Pure edits of a tape: replace, insert, delete a line, set the title.</summary>
public static class TapeEditor
{
    /// <summary>Replaces the line at <paramref name="index"/>.</summary>
    public static Tape Replace(Tape t, int index, TapeLine line)
        => t with { Lines = t.Lines.SetItem(index, line) };

    /// <summary>Inserts a line; <paramref name="index"/> equal to the line count appends.</summary>
    public static Tape Insert(Tape t, int index, TapeLine line)
        => t with { Lines = t.Lines.Insert(index, line) };

    /// <summary>Removes the line at <paramref name="index"/>.</summary>
    public static Tape Delete(Tape t, int index)
        => t with { Lines = t.Lines.RemoveAt(index) };

    /// <summary>Sets the title; a blank or whitespace-only title becomes no title.</summary>
    public static Tape WithTitle(Tape t, string? title)
        => t with { Title = string.IsNullOrWhiteSpace(title) ? null : title };
}
