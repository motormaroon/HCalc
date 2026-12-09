using HCalc.Core;

namespace HCalc.Core.Tests;

public class EvaluatorTests
{
    static TapeLine L(Op op, decimal v, string label = "") => new(op, v, Label: label);
    static TapeLine T() => new(Op.Total, 0);

    [Fact]
    public void SpecExample_ProducesRunningTotals()
    {
        var r = Evaluator.Evaluate([L(Op.Start, 120.00m), L(Op.Add, 45.00m), L(Op.Add, 38.50m), T(), L(Op.Multiply, 3), T(), L(Op.Add, 52)]);
        Assert.Equal(new decimal?[] { 120.00m, 165.00m, 203.50m, 203.50m, 610.50m, 610.50m, 662.50m }, r.Select(x => x.RunningTotal));
    }

    [Fact]
    public void PointOnePlusPointTwo_IsExactlyPointThree()
        => Assert.Equal(0.3m, Evaluator.Final([L(Op.Start, 0.1m), L(Op.Add, 0.2m)]).RunningTotal);

    [Fact]
    public void NoPrecedence_LeftToRight()
        => Assert.Equal(20m, Evaluator.Final([L(Op.Start, 2), L(Op.Add, 3), L(Op.Multiply, 4)]).RunningTotal);

    [Fact]
    public void FirstLineWithOperator_AppliesToZero()
        => Assert.Equal(-5m, Evaluator.Final([L(Op.Subtract, 5)]).RunningTotal);

    [Fact]
    public void Percent_OnAdd_IsPercentOfTotal()
        => Assert.Equal(220m, Evaluator.Final([L(Op.Start, 200), new(Op.Add, 10, IsPercent: true)]).RunningTotal);

    [Fact]
    public void Percent_OnMultiply_IsValueOverHundred()
        => Assert.Equal(50m, Evaluator.Final([L(Op.Start, 200), new(Op.Multiply, 25, IsPercent: true)]).RunningTotal);

    [Fact]
    public void DivideByZero_ErrorsThatLineAndBelow_UntilNextStart()
    {
        var r = Evaluator.Evaluate([L(Op.Start, 10), L(Op.Divide, 0), L(Op.Add, 1), T(), L(Op.Start, 7), L(Op.Add, 1)]);
        Assert.Equal(new[] { false, true, true, true, false, false }, r.Select(x => x.IsError));
        Assert.Equal(8m, r[^1].RunningTotal);
    }

    [Fact]
    public void InvalidLine_ErrorsBelow_EvenAcrossStart()
    {
        var r = Evaluator.Evaluate([L(Op.Start, 1), new(Op.Start, 0, InvalidText: "garbage"), L(Op.Add, 1), L(Op.Start, 5)]);
        Assert.Equal(new[] { false, true, true, true }, r.Select(x => x.IsError));
        Assert.Equal(CalcError.InvalidLine, r[3].Error);
    }

    [Fact]
    public void DivideByZero_ReportsReason()
        => Assert.Equal(CalcError.DivideByZero, Evaluator.Final([L(Op.Start, 1), L(Op.Divide, 0)]).Error);

    [Fact]
    public void Overflow_IsErrorNotException()
        => Assert.Equal(CalcError.Overflow, Evaluator.Final([L(Op.Start, decimal.MaxValue), L(Op.Multiply, 2)]).Error);

    [Fact]
    public void Percent_LargeTotal_NoSpuriousOverflow()
        => Assert.Equal(40_800_000_000_000_000_000_000_000_000m,
            Evaluator.Final([L(Op.Start, 40_000_000_000_000_000_000_000_000_000m), new(Op.Add, 2, IsPercent: true)]).RunningTotal);

    [Fact]
    public void EmptyTape_FinalIsZero()
        => Assert.Equal(0m, Evaluator.Final([]).RunningTotal);
}
