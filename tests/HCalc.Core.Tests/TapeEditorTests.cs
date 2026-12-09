using HCalc.Core;

namespace HCalc.Core.Tests;

public class TapeEditorTests
{
    static Tape T() => Tape.Empty(default) with { Lines = [new(Op.Start, 1), new(Op.Add, 2)] };

    [Fact]
    public void Insert_AtCount_Appends()
    {
        var t = TapeEditor.Insert(T(), 2, new TapeLine(Op.Add, 3));
        Assert.Equal(3, t.Lines.Count);
        Assert.Equal(Op.Add, t.Lines[2].Op);
        Assert.Equal(3m, t.Lines[2].Value);
    }

    [Fact]
    public void Delete_RemovesLine()
    {
        var t = TapeEditor.Delete(T(), 0);
        Assert.Single(t.Lines);
        Assert.Equal(Op.Add, t.Lines[0].Op);
        Assert.Equal(2m, t.Lines[0].Value);
    }

    [Fact]
    public void WithTitle_Whitespace_BecomesNull()
        => Assert.Null(TapeEditor.WithTitle(Tape.Empty(default) with { Title = "x" }, "   ").Title);

    [Fact]
    public void WithTitle_KeepsTitle()
        => Assert.Equal("March bills", TapeEditor.WithTitle(Tape.Empty(default), "March bills").Title);
}
