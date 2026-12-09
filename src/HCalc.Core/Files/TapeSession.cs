namespace HCalc.Core;

/// <summary>How a commit ended.</summary>
public enum CommitResult
{
    Saved,
    Skipped,
    Conflict,

    /// <summary>The folder could not be written; a recovery copy holds the tape.</summary>
    KeptInRecovery,

    /// <summary>Neither the folder nor the recovery folder could be written.</summary>
    NotSavedAnywhere,
}

/// <summary>
/// The tape that is open, and what happens to it when it is saved (§8.1, §8.4). The session
/// never throws: a save that fails leaves the tape in a recovery copy and says so.
/// </summary>
public sealed class TapeSession
{
    private readonly string _recoveryDir;
    private TapeDocument _current;

    public TapeSession(TapeStore store, string recoveryDir)
    {
        Store = store;
        _recoveryDir = recoveryDir;
        _current = TapeDocument.New(Tape.Empty(store.Time.GetLocalNow().LocalDateTime));
    }

    /// <summary>The store the open tape is saved to.</summary>
    public TapeStore Store { get; private set; }

    /// <summary>The open tape.</summary>
    public TapeDocument Current => _current;

    /// <summary>True when the last commit failed and <see cref="RetryPendingSave"/> will try again.</summary>
    public bool HasPendingSave { get; private set; }

    /// <summary>Messages for the user.</summary>
    public event EventHandler<string>? Banner;

    /// <summary>
    /// The tape on disk replaced the one that was open: the interface has to take the disk
    /// version over and clear the undo history.
    /// </summary>
    public event EventHandler<Tape>? ExternalVersionAdopted;

    /// <summary>Saves the tape.</summary>
    public CommitResult Commit(Tape tape)
    {
        var document = _current with { Tape = tape };

        try
        {
            var outcome = Store.Save(document);

            switch (outcome.Status)
            {
                case SaveStatus.Saved:
                    _current = outcome.Document;
                    HasPendingSave = false;
                    DeleteRecoveryFile();
                    return CommitResult.Saved;

                case SaveStatus.Skipped:
                    _current = outcome.Document;
                    HasPendingSave = false;
                    DeleteRecoveryFile();
                    return CommitResult.Skipped;

                default:
                    _current = outcome.Document;
                    HasPendingSave = false;
                    DeleteRecoveryFile();
                    Banner?.Invoke(this,
                        $"Saved your version as {Path.GetFileName(outcome.ConflictCopyPath ?? string.Empty)} — the tape changed outside HCalc.");
                    if (!SameTape(outcome.Document.Tape, tape))
                    {
                        ExternalVersionAdopted?.Invoke(this, outcome.Document.Tape);
                    }

                    return CommitResult.Conflict;
            }
        }
        catch (IOException)
        {
            return KeepInRecovery(tape);
        }
        catch (UnauthorizedAccessException)
        {
            return KeepInRecovery(tape);
        }
    }

    /// <summary>Gives the open tape a new title and renames its file.</summary>
    public CommitResult Rename(string? newTitle)
    {
        var renamed = TapeEditor.WithTitle(_current.Tape, newTitle);

        try
        {
            var outcome = Store.Rename(_current, newTitle);
            _current = outcome.Document;

            if (outcome.Status == SaveStatus.Conflict)
            {
                HasPendingSave = false;
                DeleteRecoveryFile();
                Banner?.Invoke(this,
                    "The tape changed outside HCalc — the original was kept and your renamed copy was saved.");
                return CommitResult.Conflict;
            }

            HasPendingSave = false;
            DeleteRecoveryFile();
            return CommitResult.Saved;
        }
        catch (IOException)
        {
            return KeepInRecovery(renamed);
        }
        catch (UnauthorizedAccessException)
        {
            return KeepInRecovery(renamed);
        }
    }

    /// <summary>Tries the pending save again; does nothing when there is none.</summary>
    public CommitResult RetryPendingSave()
        => HasPendingSave ? Commit(_current.Tape) : CommitResult.Skipped;

    /// <summary>Starts a new, empty tape.</summary>
    public void StartNew(Tape empty) => _current = TapeDocument.New(empty);

    /// <summary>
    /// Goes back to a tape that was open earlier in this run, as it was left: Undo after C
    /// (2026-12-08 undo and redo design).
    /// </summary>
    public void Resume(TapeDocument document) => _current = document;

    /// <summary>Opens a tape from disk.</summary>
    public bool Open(string path)
    {
        var document = Store.Load(path);
        if (document is null)
        {
            return false;
        }

        _current = document;
        return true;
    }

    /// <summary>
    /// Takes the version on disk over when the file changed outside HCalc. The caller has to
    /// clear the undo history.
    /// </summary>
    public bool ReloadIfChangedOnDisk()
    {
        if (_current.Path is null || !Store.ChangedOnDisk(_current))
        {
            return false;
        }

        var document = Store.Load(_current.Path);
        if (document is null)
        {
            return false;
        }

        _current = document with { Id = _current.Id };
        return true;
    }

    /// <summary>
    /// Moves to another tapes folder (§8.1): the old tape stays where it is and a fresh tape
    /// is started in the new folder.
    /// </summary>
    public void SwitchFolder(TapeStore newStore, Tape empty)
    {
        if (HasPendingSave)
        {
            Commit(_current.Tape);
        }

        Store = newStore;
        StartNew(empty);
    }

    private CommitResult KeepInRecovery(Tape tape)
    {
        // the tape stays in memory so that RetryPendingSave can save it later
        _current = _current with { Tape = tape };

        try
        {
            Store.WriteRecoveryFile(_recoveryDir, _current.Id, tape, TapeNaming.FileNameFor(tape));
            HasPendingSave = true;
            Banner?.Invoke(this,
                "Can't save to the tapes folder. Your tape is kept safe and will be saved when the folder is available.");
            return CommitResult.KeptInRecovery;
        }
        catch (Exception)
        {
            HasPendingSave = true;
            Banner?.Invoke(this,
                "Couldn't save this tape anywhere. Keep HCalc open until the tapes folder is available.");
            return CommitResult.NotSavedAnywhere;
        }
    }

    private void DeleteRecoveryFile()
    {
        try
        {
            var path = Path.Combine(_recoveryDir, _current.Id + ".txt");
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static bool SameTape(Tape a, Tape b)
        => a.Title == b.Title && a.Lines.Count == b.Lines.Count && a.Lines.SequenceEqual(b.Lines);
}
