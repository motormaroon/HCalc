namespace HCalc.Core;

/// <summary>The operator of a tape line.</summary>
public enum Op
{
    /// <summary>The first value of a calculation: it sets the running total.</summary>
    Start,

    Add,
    Subtract,
    Multiply,
    Divide,

    /// <summary>A total line: it shows the running total and does not change it.</summary>
    Total,
}

/// <summary>
/// One line of a tape. A line that could not be parsed keeps its original text in
/// <see cref="InvalidText"/> and is written back to the file verbatim.
/// </summary>
public sealed record TapeLine(
    Op Op,
    decimal Value,
    bool IsPercent = false,
    string Label = "",
    string? InvalidText = null)
{
    /// <summary>True when the line could not be parsed from a file.</summary>
    public bool IsInvalid => InvalidText is not null;
}
