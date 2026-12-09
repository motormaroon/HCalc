namespace HCalc.Core;

/// <summary>Why a line (and everything below it) shows an error.</summary>
public enum CalcError
{
    DivideByZero,
    Overflow,
    InvalidLine,
}

/// <summary>The outcome of one tape line: its running total, or the reason it failed.</summary>
public readonly record struct LineResult(decimal? RunningTotal, CalcError? Error = null)
{
    /// <summary>True when the line shows an error instead of a number.</summary>
    public bool IsError => Error is not null;
}

/// <summary>
/// Derives the running totals and the errors of a tape from its lines (§7.1).
/// </summary>
public static class Evaluator
{
    /// <summary>
    /// The running total of every line, in order. Errors stick: a divide-by-zero or an
    /// overflow lasts until the next start value, an invalid line lasts until it is fixed
    /// or deleted.
    /// </summary>
    public static IReadOnlyList<LineResult> Evaluate(IReadOnlyList<TapeLine> lines)
    {
        var results = new List<LineResult>(lines.Count);
        decimal total = 0m;
        CalcError? error = null;

        foreach (var line in lines)
        {
            if (line.IsInvalid)
            {
                error = CalcError.InvalidLine;
                results.Add(new LineResult(null, CalcError.InvalidLine));
                continue;
            }

            if (error == CalcError.InvalidLine)
            {
                results.Add(new LineResult(null, CalcError.InvalidLine));
                continue;
            }

            if (error is not null && line.Op != Op.Start)
            {
                results.Add(new LineResult(null, error));
                continue;
            }

            var result = Apply(total, line.Op, line.Value, line.IsPercent);
            if (result.IsError)
            {
                error = result.Error;
                results.Add(result);
                continue;
            }

            error = null;
            total = result.RunningTotal!.Value;
            results.Add(result);
        }

        return results;
    }

    /// <summary>The result after the last line; zero for an empty tape.</summary>
    public static LineResult Final(IReadOnlyList<TapeLine> lines)
        => lines.Count == 0 ? new LineResult(0m) : Evaluate(lines)[^1];

    /// <summary>
    /// Applies one line to the running total. Divide by zero and overflow are reported as
    /// errors instead of being thrown.
    /// </summary>
    public static LineResult Apply(decimal total, Op op, decimal value, bool isPercent)
    {
        try
        {
            switch (op)
            {
                case Op.Start:
                    return new LineResult(isPercent ? value / 100m : value);

                case Op.Add:
                    return new LineResult(total + Amount(total, op, value, isPercent));

                case Op.Subtract:
                    return new LineResult(total - Amount(total, op, value, isPercent));

                case Op.Multiply:
                    return new LineResult(total * Amount(total, op, value, isPercent));

                case Op.Divide:
                {
                    var divisor = Amount(total, op, value, isPercent);
                    return divisor == 0m
                        ? new LineResult(null, CalcError.DivideByZero)
                        : new LineResult(total / divisor);
                }

                case Op.Total:
                    return new LineResult(total);

                default:
                    return new LineResult(total);
            }
        }
        catch (OverflowException)
        {
            return new LineResult(null, CalcError.Overflow);
        }
    }

    /// <summary>
    /// The value a percent entry stands for: with <c>+</c> or <c>−</c> it is that share of
    /// the running total, otherwise it is the value divided by a hundred.
    /// </summary>
    public static decimal ResolvePercent(decimal total, Op op, decimal value)
        => op is Op.Add or Op.Subtract ? total * (value / 100m) : value / 100m;

    private static decimal Amount(decimal total, Op op, decimal value, bool isPercent)
        => isPercent ? ResolvePercent(total, op, value) : value;
}
