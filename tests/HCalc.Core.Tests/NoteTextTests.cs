using HCalc.Core;

namespace HCalc.Core.Tests;

public class NoteTextTests
{
    [Theory]
    // dictation ends a sentence with a full stop: it is dropped (§7.3)
    [InlineData("Eggs, a dozen.", "Eggs, a dozen")]
    [InlineData("  Milk, 2 litres.  ", "Milk, 2 litres")]
    // an ellipsis or a note with no full stop stays as it is
    [InlineData("Rice...", "Rice...")]
    [InlineData("Paneer, 200 g", "Paneer, 200 g")]
    [InlineData("1/2 kg - coupon", "1/2 kg - coupon")]
    [InlineData(".", "")]
    [InlineData("", "")]
    public void Tidy(string spoken, string kept) => Assert.Equal(kept, NoteText.Tidy(spoken));

    [Fact]
    public void TidyNull() => Assert.Equal("", NoteText.Tidy(null));
}
