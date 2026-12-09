using System.Globalization;
using HCalc.Core;

namespace HCalc.App.ViewModels;

/// <summary>One tape in the list of the saved tapes (§8.5).</summary>
public sealed class SavedTapeItem
{
    private SavedTapeItem(TapeSummary summary, string totalText, string copyText)
    {
        Summary = summary;
        TotalText = totalText;
        CopyText = copyText;
    }

    /// <summary>Builds the row of the list from what the store knows about the tape.</summary>
    public static SavedTapeItem For(TapeSummary summary, NumberDisplay numbers) => new(
        summary,
        NumberFormatter.Format(summary.FinalTotal, numbers),
        summary.FinalTotal is null ? "" : NumberFormatter.FormatForCopy(summary.FinalTotal.Value, numbers));

    /// <summary>What the store knows about the tape.</summary>
    public TapeSummary Summary { get; }

    /// <summary>The file the tape lives in.</summary>
    public string Path => Summary.Path;

    /// <summary>The title of the tape, or its date and time when it has none.</summary>
    public string DisplayName => Summary.DisplayName;

    /// <summary>When the tape was changed the last time.</summary>
    public string ModifiedText => Summary.Modified.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    /// <summary>The final total of the tape as the list shows it.</summary>
    public string TotalText { get; }

    /// <summary>The final total as it goes to the clipboard (§10).</summary>
    public string CopyText { get; }
}
