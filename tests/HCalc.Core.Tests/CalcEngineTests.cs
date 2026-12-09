using HCalc.Core;
using Microsoft.Extensions.Time.Testing;

namespace HCalc.Core.Tests;

public class CalcEngineTests
{
    CalcEngine E() => new(new FakeTimeProvider(new DateTimeOffset(2026, 12, 7, 14, 32, 5, TimeSpan.Zero)));

    void Keys(CalcEngine e, string s)
    {
        foreach (var c in s)
        {
            switch (c)
            {
                case '+': e.Operator(Op.Add); break;
                case '-': e.Operator(Op.Subtract); break;
                case '*': e.Operator(Op.Multiply); break;
                case '/': e.Operator(Op.Divide); break;
                case '=': e.Equals(); break;
                case '.': e.DecimalPoint(); break;
                case '%': e.Percent(); break;
                default: e.Digit(c); break;
            }
        }
    }

    [Fact]
    public void SpecExample_BuildsExpectedLines()
    {
        var e = E(); Keys(e, "120+45+38.5=*3=");
        Assert.Equal(new[] { Op.Start, Op.Add, Op.Add, Op.Total, Op.Multiply, Op.Total }, e.Tape.Lines.Select(l => l.Op));
        Assert.Equal(610.5m, e.DisplayValue);
    }

    [Fact]
    public void OperatorTwice_ReplacesPending()
    {
        var e = E(); Keys(e, "5+-3=");
        Assert.Equal(2m, e.DisplayValue);
        Assert.Equal(3, e.Tape.Lines.Count);
    }

    [Fact]
    public void EqualsTwice_AddsOneTotal()
    {
        var e = E(); Keys(e, "5+3==");
        Assert.Single(e.Tape.Lines, l => l.Op == Op.Total);
    }

    [Fact]
    public void DigitAfterEquals_StartsNewStartLineInSameTape()
    {
        var e = E(); Keys(e, "5+3=7+1=");
        Assert.Equal(Op.Start, e.Tape.Lines[3].Op);
        Assert.Equal(8m, e.DisplayValue);
    }

    [Fact]
    public void OperatorAfterEquals_ContinuesFromTotal()
    {
        var e = E(); Keys(e, "5+3=*2=");
        Assert.Equal(16m, e.DisplayValue);
    }

    [Fact]
    public void Percent_AddsPercentOfTotal_AndStoresPercentLine()
    {
        var e = E(); Keys(e, "200+10%=");
        Assert.Equal(220m, e.DisplayValue);
        Assert.True(e.Tape.Lines[1].IsPercent);
        Assert.Equal(10m, e.Tape.Lines[1].Value);
    }

    [Fact]
    public void Clear_EndsTape_AndDiscardsEntry()
    {
        var e = E(); Keys(e, "5+3"); e.Clear();
        Assert.Empty(e.Tape.Lines);
        Assert.Equal("", e.Entry);
        Assert.Null(e.Pending);
    }

    [Fact]
    public void ClearEntry_KeepsTape()
    {
        var e = E(); Keys(e, "5+3"); e.ClearEntry();
        Assert.Equal("", e.Entry);
        Assert.Single(e.Tape.Lines);
        Assert.Equal(Op.Add, e.Pending);
    }

    [Fact]
    public void Negate_WithoutEntry_NegatesResult()
    {
        var e = E(); Keys(e, "5+3="); e.Negate();
        Assert.Equal("-8", e.Entry);
    }

    [Fact]
    public void Entry_LimitedTo16Digits()
    {
        var e = E(); Keys(e, "12345678901234567890");
        Assert.Equal("1234567890123456", e.Entry);
    }

    [Theory]
    [InlineData("15", "1500")]
    [InlineData("", "0")]
    [InlineData("0", "0")]
    [InlineData("0.", "0.00")]
    [InlineData("2.5", "2.500")]
    public void DoubleZero_TypesTwoZeros_ButNeverLeadingOnes(string before, string after)
    {
        var e = E(); Keys(e, before); e.DoubleZero();
        Assert.Equal(after, e.Entry);
    }

    [Fact]
    public void DoubleZero_RespectsTheDigitLimit()
    {
        var e = E(); Keys(e, "123456789012345"); e.DoubleZero();
        Assert.Equal("1234567890123450", e.Entry);
    }

    [Fact]
    public void DecimalPoint_OnEmptyEntry_GivesZeroPoint()
    {
        var e = E(); Keys(e, ".5");
        Assert.Equal("0.5", e.Entry);
    }

    [Fact]
    public void EntryLabel_IsStoredOnCommittedLine()
    {
        var e = E(); Keys(e, "45"); e.EntryLabel = "Lunch"; Keys(e, "+");
        Assert.Equal("Lunch", e.Tape.Lines[0].Label);
        Assert.Equal("", e.EntryLabel);
    }

    [Fact]
    public void ForReopened_DigitAdds()
    {
        var t = Tape.Empty(DateTime.Now) with { Lines = [new(Op.Start, 610.50m), new(Op.Total, 0)] };
        var e = CalcEngine.ForReopened(new FakeTimeProvider(), t); Keys(e, "52=");
        Assert.Equal(662.50m, e.DisplayValue);
    }

    [Fact]
    public void Paste_Many_AddsLines_AsOneUndoStep()
    {
        var e = E(); e.Paste([1m, 2m, 3m]);
        Assert.Equal(6m, e.DisplayValue);
        Assert.Equal(3, e.Tape.Lines.Count);
        e.Undo();
        Assert.Empty(e.Tape.Lines);
    }

    [Fact]
    public void Paste_One_BecomesEntry()
    {
        var e = E(); e.Paste([42.5m]);
        Assert.Equal("42.5", e.Entry);
        Assert.Empty(e.Tape.Lines);
    }

    [Fact]
    public void Edit_RecalculatesAndUndoRedoWork()
    {
        var e = E(); Keys(e, "120+38.5=");
        e.Edit(t => TapeEditor.Replace(t, 1, t.Lines[1] with { Value = 48.50m }));
        Assert.Equal(168.50m, e.DisplayValue);
        e.Undo();
        Assert.Equal(158.5m, e.DisplayValue);
        e.Redo();
        Assert.Equal(168.50m, e.DisplayValue);
    }

    [Fact]
    public void ClearEntry_IsUndoable()
    {
        var e = E(); Keys(e, "120+45.5");
        e.ClearEntry();
        Assert.Equal("", e.Entry);
        Assert.True(e.CanUndo);
        e.Undo();
        Assert.Equal("45.5", e.Entry);
        Assert.Single(e.Tape.Lines);
        e.Redo();
        Assert.Equal("", e.Entry);
    }

    [Fact]
    public void ClearEntry_WithNothingTyped_RecordsNothing()
    {
        var e = E();
        e.ClearEntry();
        Assert.False(e.CanUndo);
    }

    [Fact]
    public void CanUndoCanRedo_FollowTheHistory()
    {
        var e = E();
        Assert.False(e.CanUndo);
        Keys(e, "1+");
        Assert.True(e.CanUndo);
        Assert.False(e.CanRedo);
        e.Undo();
        Assert.False(e.CanUndo);
        Assert.True(e.CanRedo);
    }

    [Fact]
    public void ActionRecorded_RaisedForNewActions_NotForUndoRedo()
    {
        var e = E(); int n = 0; e.ActionRecorded += (_, _) => n++;
        Keys(e, "1+2");
        Assert.Equal(1, n);
        e.ClearEntry();
        Assert.Equal(2, n);
        e.Undo(); e.Redo();
        Assert.Equal(2, n);
    }

    [Fact]
    public void ReplaceTape_ClearHistory_DisablesUndo_KeepsEntry()
    {
        var e = E(); Keys(e, "1+2+7"); e.ReplaceTape(Tape.Empty(DateTime.Now), clearHistory: true);
        Assert.Equal("7", e.Entry);
        e.Undo();
        Assert.Empty(e.Tape.Lines);
    }

    [Fact]
    public void TapeCommitted_RaisedOnCommit_NotOnDigits()
    {
        var e = E(); int n = 0; e.TapeCommitted += (_, _) => n++;
        Keys(e, "123");
        Assert.Equal(0, n);
        Keys(e, "+");
        Assert.Equal(1, n);
    }

    [Fact]
    public void EqualsWithEntry_IsOneUndoStepAndOneCommit()
    {
        var e = E(); Keys(e, "5+"); int n = 0; e.TapeCommitted += (_, _) => n++;
        Keys(e, "3=");
        Assert.Equal(1, n);
        e.Undo();
        Assert.Single(e.Tape.Lines);
        Assert.Equal(Op.Add, e.Pending);
        Assert.Equal("3", e.Entry);
    }

    [Fact]
    public void PercentEntry_DisplayShowsResolvedValue()
    {
        var e = E(); Keys(e, "200+10%");
        Assert.Equal(20m, e.DisplayValue);
    }

    [Fact]
    public void DivideByZero_DisplayErrorReason()
    {
        var e = E(); Keys(e, "5/0=");
        Assert.Null(e.DisplayValue);
        Assert.Equal(CalcError.DivideByZero, e.DisplayError);
    }

    [Fact]
    public void State_RoundTripsThroughConstructor()
    {
        var e = E(); Keys(e, "5+3"); e.EntryLabel = "x";
        var e2 = new CalcEngine(new FakeTimeProvider(), e.State);
        Assert.Equal(("3", Op.Add, "x"), (e2.Entry, e2.Pending, e2.EntryLabel));
        Assert.Equal(e.Tape.Lines, e2.Tape.Lines);
    }
}
