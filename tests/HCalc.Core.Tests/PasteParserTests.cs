using HCalc.Core;

namespace HCalc.Core.Tests;

public class PasteParserTests
{
    [Fact]
    public void Single() => Assert.Equal([42.5m], PasteParser.Parse(" 42.5 "));

    [Fact]
    public void ExcelColumn() => Assert.Equal([1250m, 3.5m, -20m], PasteParser.Parse("$1,250.00\r\n3.5\r\n(20)\r\n"));

    [Fact]
    public void TabRow_SkipsText() => Assert.Equal([10m, 20m], PasteParser.Parse("Item\t10\t€ 20\tnote"));

    [Fact]
    public void NothingNumeric_IsEmpty() => Assert.Empty(PasteParser.Parse("hello"));
}
