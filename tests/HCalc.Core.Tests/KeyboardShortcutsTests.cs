using HCalc.Core;

namespace HCalc.Core.Tests;

/// <summary>
/// The shortcut tables in README.md and docs/design.md (§11) are the list the settings window
/// shows, row for row: changing a shortcut means changing KeyboardShortcuts.All and both tables.
/// </summary>
public class KeyboardShortcutsTests
{
    [Theory]
    [InlineData("README.md")]
    [InlineData("docs/design.md")]
    public void TableMatchesTheList(string document)
    {
        var lines = File.ReadAllLines(Path.Combine(RepoRoot(), document));
        var header = Array.FindIndex(lines, line => line.Trim() == "| Key | Action |");
        Assert.True(header >= 0, $"{document} has no shortcut table");

        var rows = lines.Skip(header + 2).TakeWhile(line => line.StartsWith('|')).Select(line => line.Trim());
        Assert.Equal(KeyboardShortcuts.All.Select(s => s.MarkdownRow), rows);
    }

    [Fact]
    public void KeysTextDropsTheCodeMarks()
        => Assert.Equal("0–9, . (and numpad)", KeyboardShortcuts.All[0].KeysText);

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "HCalc.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("HCalc.slnx not found above the test folder");
    }
}
