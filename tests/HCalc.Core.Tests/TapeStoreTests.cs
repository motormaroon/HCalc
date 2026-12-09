using Microsoft.Extensions.Time.Testing;
using HCalc.Core;

namespace HCalc.Core.Tests;

public class TapeStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "hcalc-store-" + Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 7, 14, 32, 5, TimeSpan.Zero));
    private readonly DateTime _created = new(2026, 12, 7, 14, 32, 5);

    public TapeStoreTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, true);
            }
        }
        catch (IOException)
        {
            // a leftover temp folder is not worth failing a test over
        }
    }

    TapeStore Store => new(_folder, _time);

    static Tape TapeOf(string? title = null, params TapeLine[] lines) => new(title, new DateTime(2026, 12, 7, 14, 32, 5), [.. lines]);

    /// <summary>
    /// A change made outside HCalc. The write time is moved on so that the change is
    /// visible in the (time, size) stamp even when the new content has the same length.
    /// </summary>
    static void ExternalEdit(string path, string text)
    {
        File.WriteAllText(path, text);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
    }

    [Fact]
    public void Save_NewTape_WritesTimestampFile_AndStamp()
    {
        var store = Store;
        var outcome = store.Save(TapeDocument.New(TapeOf(null, new TapeLine(Op.Start, 5))));

        Assert.Equal(SaveStatus.Saved, outcome.Status);
        Assert.NotNull(outcome.Document.Path);
        Assert.Equal("2026-12-07 143205.txt", Path.GetFileName(outcome.Document.Path));
        Assert.NotNull(outcome.Document.Stamp);
        Assert.True(File.Exists(outcome.Document.Path));
    }

    [Fact]
    public void Save_EmptyNewTape_Skipped_WritesNothing()
    {
        var store = Store;
        var outcome = store.Save(TapeDocument.New(TapeOf()));

        Assert.Equal(SaveStatus.Skipped, outcome.Status);
        Assert.Empty(Directory.GetFiles(_folder));
    }

    [Fact]
    public void Save_EmptiedSavedTape_WritesHeaderOnly()
    {
        var store = Store;
        var created = new DateTime(2026, 12, 7, 14, 32, 5);
        var saved = store.Save(TapeDocument.New(new Tape(null, created, [new TapeLine(Op.Start, 5)])));

        var emptied = store.Save(saved.Document with { Tape = Tape.Empty(created) });

        Assert.Equal(SaveStatus.Saved, emptied.Status);
        Assert.Equal(TapeFile.Write(Tape.Empty(created)), File.ReadAllText(emptied.Document.Path!));
    }

    [Fact]
    public void Save_Titled_UsesTitleFileName_UniqueOnCollision()
    {
        var store = Store;
        var tape = TapeOf("March bills", new TapeLine(Op.Start, 5));

        var first = store.Save(TapeDocument.New(tape));
        var second = store.Save(TapeDocument.New(tape));

        Assert.Equal("March bills.txt", Path.GetFileName(first.Document.Path));
        Assert.Equal("March bills (2).txt", Path.GetFileName(second.Document.Path));
    }

    [Fact]
    public void Save_LeavesNoTmpFile()
    {
        var store = Store;
        store.Save(TapeDocument.New(TapeOf("March bills", new TapeLine(Op.Start, 5))));

        Assert.DoesNotContain(Directory.GetFiles(_folder), f => f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Save_ExternalChange_WritesConflictCopy_AndReturnsDiskVersion()
    {
        var store = Store;
        var saved = store.Save(TapeDocument.New(TapeOf("March bills", new TapeLine(Op.Start, 5))));
        var path = saved.Document.Path!;

        ExternalEdit(path, TapeFile.Write(TapeOf("March bills", new TapeLine(Op.Start, 999))));

        var outcome = store.Save(saved.Document);

        Assert.Equal(SaveStatus.Conflict, outcome.Status);
        Assert.NotNull(outcome.ConflictCopyPath);
        Assert.Contains("5", File.ReadAllText(outcome.ConflictCopyPath!));
        Assert.Equal(999m, outcome.Document.Tape.Lines[0].Value);
        Assert.Equal(path, outcome.Document.Path);
        Assert.Equal(saved.Document.Id, outcome.Document.Id);
        Assert.Equal(999m, TapeFile.Read(File.ReadAllText(path), default)!.Lines[0].Value);
    }

    [Fact]
    public void Save_ExternalFileNoLongerATape_LeavesItAndPointsToConflictCopy()
    {
        var store = Store;
        var saved = store.Save(TapeDocument.New(TapeOf("March bills", new TapeLine(Op.Start, 5))));
        var path = saved.Document.Path!;

        ExternalEdit(path, "not a tape\n");

        var outcome = store.Save(saved.Document);

        Assert.Equal(SaveStatus.Conflict, outcome.Status);
        Assert.Equal(outcome.ConflictCopyPath, outcome.Document.Path);
        Assert.Equal("not a tape\n", File.ReadAllText(path));
    }

    [Fact]
    public void Save_FileDeletedExternally_RewritesIt()
    {
        var store = Store;
        var saved = store.Save(TapeDocument.New(TapeOf("March bills", new TapeLine(Op.Start, 5))));
        var path = saved.Document.Path!;

        File.Delete(path);

        var outcome = store.Save(saved.Document);

        Assert.Equal(SaveStatus.Saved, outcome.Status);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void ChangedOnDisk_DetectsEdit()
    {
        var store = Store;
        var saved = store.Save(TapeDocument.New(TapeOf("March bills", new TapeLine(Op.Start, 5))));

        Assert.False(store.ChangedOnDisk(saved.Document));

        ExternalEdit(saved.Document.Path!, "changed");

        Assert.True(store.ChangedOnDisk(saved.Document));
    }

    [Fact]
    public void Rename_MovesFile_AndUpdatesHeader()
    {
        var store = Store;
        var saved = store.Save(TapeDocument.New(TapeOf("March bills", new TapeLine(Op.Start, 5))));

        var outcome = store.Rename(saved.Document, "Car");

        Assert.Equal(SaveStatus.Saved, outcome.Status);
        Assert.Equal("Car.txt", Path.GetFileName(outcome.Document.Path!));
        Assert.False(File.Exists(saved.Document.Path!));
        Assert.Contains("# Title: Car", File.ReadAllText(outcome.Document.Path!));
    }

    [Fact]
    public void Rename_ToBlank_RevertsToTimestampName()
    {
        var store = Store;
        var saved = store.Save(TapeDocument.New(TapeOf("March bills", new TapeLine(Op.Start, 5))));

        var outcome = store.Rename(saved.Document, null);

        Assert.Equal(SaveStatus.Saved, outcome.Status);
        Assert.Equal("2026-12-07 143205.txt", Path.GetFileName(outcome.Document.Path!));
    }

    [Fact]
    public void Rename_WhenOriginalChangedExternally_KeepsBoth()
    {
        var store = Store;
        var saved = store.Save(TapeDocument.New(TapeOf("March bills", new TapeLine(Op.Start, 5))));
        var original = saved.Document.Path!;

        ExternalEdit(original, TapeFile.Write(TapeOf("March bills", new TapeLine(Op.Start, 999))));

        var outcome = store.Rename(saved.Document, "Car");

        Assert.Equal(SaveStatus.Conflict, outcome.Status);
        Assert.True(File.Exists(original));
        Assert.True(File.Exists(outcome.Document.Path!));
        Assert.NotEqual(original, outcome.Document.Path);
    }

    [Fact]
    public void Rename_SameTitle_KeepsOneFile()
    {
        var store = Store;
        var saved = store.Save(TapeDocument.New(TapeOf("March bills", new TapeLine(Op.Start, 5))));
        var original = saved.Document.Path!;

        var outcome = store.Rename(saved.Document, "March bills");

        Assert.Equal(SaveStatus.Saved, outcome.Status);
        Assert.Equal(original, outcome.Document.Path);
        Assert.Equal(["March bills.txt"], Directory.GetFiles(_folder, "*.txt").Select(Path.GetFileName));
        Assert.Contains("# Title: March bills", File.ReadAllText(original));
    }

    [Fact]
    public void Rename_CaseOnlyChange_RenamesFile()
    {
        var store = Store;
        var saved = store.Save(TapeDocument.New(TapeOf("March bills", new TapeLine(Op.Start, 5))));
        var original = saved.Document.Path!;

        var outcome = store.Rename(saved.Document, "march bills");

        Assert.Equal(SaveStatus.Saved, outcome.Status);
        Assert.Equal("march bills.txt", Path.GetFileName(outcome.Document.Path!));
        Assert.True(File.Exists(outcome.Document.Path!));
        Assert.Equal(["march bills.txt"], Directory.GetFiles(_folder, "*.txt").Select(Path.GetFileName));
        Assert.Contains("# Title: march bills", File.ReadAllText(outcome.Document.Path!));
    }

    [Fact]
    public void List_NewestFirst_SkipsNonTapes_ComputesTotals()
    {
        var store = Store;
        var march = store.Save(TapeDocument.New(TapeOf("March bills", new TapeLine(Op.Start, 5), new TapeLine(Op.Add, 2))));
        var april = store.Save(TapeDocument.New(TapeOf("April bills", new TapeLine(Op.Start, 9))));

        File.SetLastWriteTimeUtc(march.Document.Path!, new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(april.Document.Path!, new DateTime(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc));
        File.WriteAllText(Path.Combine(_folder, "notes.txt"), "shopping list");

        var list = store.List();

        Assert.Equal(2, list.Count);
        Assert.Equal("April bills", list[0].DisplayName);
        Assert.Equal("March bills", list[1].DisplayName);
        Assert.Equal(9m, list[0].FinalTotal);
        Assert.Equal(7m, list[1].FinalTotal);
    }

    [Fact]
    public void RecoverFrom_UsesTarget_NeverOverwrites()
    {
        var store = Store;
        var recoveryDir = Path.Combine(_folder, "recovery");
        Directory.CreateDirectory(recoveryDir);

        File.WriteAllText(Path.Combine(_folder, "A.txt"), "existing");

        store.WriteRecoveryFile(recoveryDir, Guid.NewGuid(), TapeOf("A", new TapeLine(Op.Start, 5)), "A.txt");

        var recovered = store.RecoverFrom(recoveryDir);

        Assert.Single(recovered);
        Assert.Equal("A (recovered).txt", Path.GetFileName(recovered[0]));
        Assert.Equal("existing", File.ReadAllText(Path.Combine(_folder, "A.txt")));
        Assert.Empty(Directory.GetFiles(recoveryDir));
        Assert.Equal(5m, TapeFile.Read(File.ReadAllText(recovered[0]), default)!.Lines[0].Value);
    }
}
