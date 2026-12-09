using Microsoft.Extensions.Time.Testing;
using HCalc.Core;

namespace HCalc.Core.Tests;

public class TapeSessionTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "hcalc-session-" + Guid.NewGuid().ToString("N"));
    private readonly string _recoveryDir = Path.Combine(Path.GetTempPath(), "hcalc-recovery-" + Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 7, 14, 32, 5, TimeSpan.Zero));
    private readonly DateTime _created = new(2026, 12, 7, 14, 32, 5);

    public TapeSessionTests()
    {
        Directory.CreateDirectory(_folder);
        Directory.CreateDirectory(_recoveryDir);
    }

    public void Dispose()
    {
        foreach (var folder in new[] { _folder, _recoveryDir })
        {
            try
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
            catch (IOException)
            {
                // a leftover temp folder is not worth failing a test over
            }
        }
    }

    /// <summary>A store whose saves and renames fail while the flag is set.</summary>
    sealed class FlakyStore(string folder, TimeProvider time) : TapeStore(folder, time)
    {
        public bool Fail { get; set; }
        public int SaveCount { get; private set; }

        public override SaveOutcome Save(TapeDocument doc)
        {
            SaveCount++;
            if (Fail)
            {
                throw new IOException("the folder is not there");
            }

            return base.Save(doc);
        }

        public override SaveOutcome Rename(TapeDocument doc, string? newTitle)
        {
            if (Fail)
            {
                throw new IOException("the folder is not there");
            }

            return base.Rename(doc, newTitle);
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
    public void Commit_SavesAndUpdatesCurrent()
    {
        var session = new TapeSession(Store, _recoveryDir);

        var result = session.Commit(TapeOf(null, new TapeLine(Op.Start, 5)));

        Assert.Equal(CommitResult.Saved, result);
        Assert.NotNull(session.Current.Path);
        Assert.True(File.Exists(session.Current.Path!));
        Assert.False(session.HasPendingSave);
    }

    [Fact]
    public void Commit_WhenSaveThrows_WritesRecoveryAndRaisesBanner()
    {
        var session = new TapeSession(new FlakyStore(_folder, _time) { Fail = true }, _recoveryDir);
        string? banner = null;
        session.Banner += (_, message) => banner = message;

        var result = session.Commit(TapeOf("March bills", new TapeLine(Op.Start, 5)));

        Assert.Equal(CommitResult.KeptInRecovery, result);
        Assert.NotNull(banner);
        Assert.True(session.HasPendingSave);
        Assert.True(File.Exists(Path.Combine(_recoveryDir, session.Current.Id + ".txt")));
    }

    [Fact]
    public void Commit_TwoTapesSameTitle_RecoveryFilesDoNotCollide()
    {
        var first = new TapeSession(new FlakyStore(_folder, _time) { Fail = true }, _recoveryDir);
        var second = new TapeSession(new FlakyStore(_folder, _time) { Fail = true }, _recoveryDir);

        first.Commit(TapeOf("Same title", new TapeLine(Op.Start, 5)));
        second.Commit(TapeOf("Same title", new TapeLine(Op.Start, 5)));

        Assert.Equal(2, Directory.GetFiles(_recoveryDir).Length);
    }

    [Fact]
    public void Commit_RecoveryAlsoFails_NotSavedAnywhere_NoThrow()
    {
        var notAFolder = Path.Combine(_folder, "recovery-file");
        File.WriteAllText(notAFolder, "x");
        var session = new TapeSession(new FlakyStore(_folder, _time) { Fail = true }, notAFolder);
        string? banner = null;
        session.Banner += (_, message) => banner = message;

        var result = session.Commit(TapeOf("March bills", new TapeLine(Op.Start, 5)));

        Assert.Equal(CommitResult.NotSavedAnywhere, result);
        Assert.NotNull(banner);
    }

    [Fact]
    public void RetryPendingSave_SucceedsWhenFolderReturns_DeletesRecoveryCopy()
    {
        var store = new FlakyStore(_folder, _time) { Fail = true };
        var session = new TapeSession(store, _recoveryDir);
        session.Commit(TapeOf("March bills", new TapeLine(Op.Start, 5)));
        var recoveryFile = Path.Combine(_recoveryDir, session.Current.Id + ".txt");

        Assert.True(session.HasPendingSave);
        Assert.True(File.Exists(recoveryFile));

        store.Fail = false;
        var result = session.RetryPendingSave();

        Assert.Equal(CommitResult.Saved, result);
        Assert.False(session.HasPendingSave);
        Assert.False(File.Exists(recoveryFile));
        Assert.True(File.Exists(session.Current.Path!));
    }

    [Fact]
    public void Commit_AfterConflict_RaisesAdopted_AndNextCommitKeepsExternalLines()
    {
        var session = new TapeSession(Store, _recoveryDir);
        session.Commit(TapeOf(null, new TapeLine(Op.Start, 5)));
        var path = session.Current.Path!;

        ExternalEdit(path, TapeFile.Write(TapeOf(null, new TapeLine(Op.Start, 5), new TapeLine(Op.Add, 6))));

        Tape? adopted = null;
        session.ExternalVersionAdopted += (_, tape) => adopted = tape;

        var result = session.Commit(TapeOf(null, new TapeLine(Op.Start, 5)));

        Assert.Equal(CommitResult.Conflict, result);
        Assert.NotNull(adopted);
        Assert.Equal(2, adopted!.Lines.Count);

        var next = adopted with { Lines = adopted.Lines.Add(new TapeLine(Op.Add, 1)) };
        var second = session.Commit(next);

        Assert.Equal(CommitResult.Saved, second);
        var lines = TapeFile.Read(File.ReadAllText(path), default)!.Lines;
        Assert.Equal(3, lines.Count);
        Assert.Equal(1m, lines[2].Value);
    }

    [Fact]
    public void ReloadIfChangedOnDisk_ReloadsExternalEdit()
    {
        var session = new TapeSession(Store, _recoveryDir);
        session.Commit(TapeOf(null, new TapeLine(Op.Start, 5)));
        var path = session.Current.Path!;

        ExternalEdit(path, TapeFile.Write(TapeOf(null, new TapeLine(Op.Start, 5), new TapeLine(Op.Add, 6))));

        Assert.True(session.ReloadIfChangedOnDisk());
        Assert.Equal(2, session.Current.Tape.Lines.Count);
        Assert.False(session.ReloadIfChangedOnDisk());
    }

    [Fact]
    public void SwitchFolder_StartsFreshTape_OldFileUntouched()
    {
        var session = new TapeSession(Store, _recoveryDir);
        session.Commit(TapeOf("March bills", new TapeLine(Op.Start, 5)));
        var oldPath = session.Current.Path!;

        var newFolder = Path.Combine(Path.GetTempPath(), "hcalc-other-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(newFolder);
        try
        {
            session.SwitchFolder(new TapeStore(newFolder, _time), Tape.Empty(_created));

            Assert.Null(session.Current.Path);
            Assert.Empty(session.Current.Tape.Lines);
            Assert.True(File.Exists(oldPath));
        }
        finally
        {
            Directory.Delete(newFolder, true);
        }
    }

    [Fact]
    public void Session_Rename_SameTitle_NoBanner()
    {
        var session = new TapeSession(Store, _recoveryDir);
        session.Commit(TapeOf("March bills", new TapeLine(Op.Start, 5)));

        string? banner = null;
        session.Banner += (_, message) => banner = message;

        var result = session.Rename("March bills");

        Assert.Equal(CommitResult.Saved, result);
        Assert.Null(banner);
        Assert.Equal("March bills.txt", Path.GetFileName(session.Current.Path!));
        Assert.Single(Directory.GetFiles(_folder, "*.txt"));
    }
}
