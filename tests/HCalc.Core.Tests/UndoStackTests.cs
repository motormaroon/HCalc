using HCalc.Core;

namespace HCalc.Core.Tests;

public class UndoStackTests
{
    [Fact]
    public void Empty_HasNothingEitherWay()
    {
        var s = new UndoStack<string>();
        Assert.False(s.CanUndo);
        Assert.False(s.CanRedo);
        Assert.Null(s.Undo("now"));
        Assert.Null(s.Redo("now"));
    }

    [Fact]
    public void UndoThenRedo_SwapsTheCurrentOne()
    {
        var s = new UndoStack<string>();
        s.Record("old");

        Assert.Equal("old", s.Undo("new"));
        Assert.True(s.CanRedo);
        Assert.Equal("new", s.Redo("old"));
        Assert.True(s.CanUndo);
    }

    [Fact]
    public void Record_DropsTheRedo()
    {
        var s = new UndoStack<string>();
        s.Record("a");
        s.Undo("b");
        s.Record("c");
        Assert.False(s.CanRedo);
    }

    [Fact]
    public void Record_KeepsOnlyTheNewest()
    {
        var s = new UndoStack<int>(capacity: 2);
        s.Record(1); s.Record(2); s.Record(3);

        Assert.Equal(3, s.Undo(0));
        Assert.Equal(2, s.Undo(0));
        Assert.False(s.CanUndo);
    }

    [Fact]
    public void Clear_ForgetsBoth()
    {
        var s = new UndoStack<string>();
        s.Record("a"); s.Record("b"); s.Undo("c");
        s.Clear();
        Assert.False(s.CanUndo);
        Assert.False(s.CanRedo);
    }
}
