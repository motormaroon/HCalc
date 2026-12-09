namespace HCalc.Core;

/// <summary>What a tape too narrow for all three columns keeps beside the entry.</summary>
public enum NarrowTapeShows
{
    /// <summary>The names stay; the running totals are hidden.</summary>
    Names,

    /// <summary>The running totals stay; the names are hidden.</summary>
    RunningTotals,

    /// <summary>Only the entries.</summary>
    EntriesOnly,
}

/// <summary>Which of the optional columns of a tape line are shown (2026-12-08 narrow tape design).</summary>
public readonly record struct TapeColumns(bool ShowName, bool ShowTotal)
{
    /// <summary>All three columns.</summary>
    public static TapeColumns All => new(true, true);

    /// <summary>
    /// The columns for a tape of the given width. All three fit when the width holds the
    /// entry, a name column of at least <paramref name="minNameWidth"/> and the running
    /// total; otherwise the owner's choice decides. A width of 0 (not measured yet) shows all.
    /// </summary>
    public static TapeColumns For(
        double width, double entryWidth, double minNameWidth, double totalWidth, NarrowTapeShows narrow)
    {
        if (width <= 0 || width >= entryWidth + minNameWidth + totalWidth)
            return All;

        return narrow switch
        {
            NarrowTapeShows.RunningTotals => new(false, true),
            NarrowTapeShows.EntriesOnly => new(false, false),
            _ => new(true, false),
        };
    }
}
