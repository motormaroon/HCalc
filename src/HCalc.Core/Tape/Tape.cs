using System.Collections.Immutable;

namespace HCalc.Core;

/// <summary>A tape: an ordered list of lines with a title and a creation time.</summary>
public sealed record Tape(string? Title, DateTime Created, ImmutableList<TapeLine> Lines)
{
    /// <summary>A new, empty tape.</summary>
    public static Tape Empty(DateTime created) => new(null, created, ImmutableList<TapeLine>.Empty);
}
