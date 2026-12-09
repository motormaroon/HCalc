using System.Globalization;
using System.Text;

namespace HCalc.Core;

/// <summary>What HCalc knows about a file on disk.</summary>
public readonly record struct FileStamp(DateTime LastWriteUtc, long Length);

/// <summary>
/// A tape with the file it belongs to. The id is stable for the life of the document in this
/// app session; it names its recovery file.
/// </summary>
public sealed record TapeDocument(Guid Id, string? Path, Tape Tape, FileStamp? Stamp)
{
    /// <summary>A document that has never been saved.</summary>
    public static TapeDocument New(Tape tape) => new(Guid.NewGuid(), null, tape, null);
}

/// <summary>How a save ended.</summary>
public enum SaveStatus
{
    Saved,
    Skipped,
    Conflict,
}

/// <summary>The result of a save.</summary>
public sealed record SaveOutcome(SaveStatus Status, TapeDocument Document, string? ConflictCopyPath);

/// <summary>A tape in the saved tapes list.</summary>
public sealed record TapeSummary(string Path, string DisplayName, DateTime Modified, decimal? FinalTotal);

/// <summary>
/// Saves and reads tapes in a folder (§8.4): atomic writes, no tape is ever overwritten
/// behind the owner's back, and a failed save can be recovered.
/// </summary>
public class TapeStore
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public TapeStore(string folder, TimeProvider time)
    {
        Folder = folder;
        Time = time;
    }

    /// <summary>The folder the tapes live in.</summary>
    public string Folder { get; }

    /// <summary>The clock used for file names and timestamps.</summary>
    public TimeProvider Time { get; }

    /// <summary>
    /// Writes the tape. Throws <see cref="IOException"/> or
    /// <see cref="UnauthorizedAccessException"/> when the folder cannot be written.
    /// </summary>
    public virtual SaveOutcome Save(TapeDocument doc)
    {
        if (doc.Tape.Lines.Count == 0 && doc.Path is null)
        {
            return new SaveOutcome(SaveStatus.Skipped, doc, null);
        }

        var isNew = doc.Path is null;
        var path = doc.Path ?? Path.Combine(Folder, UniqueName(TapeNaming.FileNameFor(doc.Tape)));
        var text = TapeFile.Write(doc.Tape);
        var temp = TempPath(path);

        try
        {
            File.WriteAllText(temp, text, Utf8NoBom);

            if (File.Exists(path))
            {
                var diskStamp = StampOf(path);
                if (doc.Stamp is null || doc.Stamp != diskStamp)
                {
                    return Conflict(doc, temp, path);
                }
            }

            if (isNew)
            {
                try
                {
                    File.Move(temp, path, overwrite: false);
                }
                catch (IOException)
                {
                    // the name was taken in the meantime: take the next one and try once more
                    path = Path.Combine(Folder, UniqueName(Path.GetFileName(path)));
                    File.Move(temp, path, overwrite: false);
                }
            }
            else
            {
                File.Move(temp, path, overwrite: true);
            }
        }
        catch
        {
            TryDelete(temp);
            throw;
        }

        return new SaveOutcome(SaveStatus.Saved, doc with { Path = path, Stamp = StampOf(path) }, null);
    }

    /// <summary>Reads a tape from disk; null when the file is missing or not an HCalc tape.</summary>
    public TapeDocument? Load(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }

        var tape = TapeFile.Read(text, Time.GetLocalNow().LocalDateTime);
        return tape is null ? null : new TapeDocument(Guid.NewGuid(), path, tape, StampOf(path));
    }

    /// <summary>True when the file on disk changed since HCalc read or wrote it.</summary>
    public bool ChangedOnDisk(TapeDocument doc)
    {
        if (doc.Path is null || !File.Exists(doc.Path))
        {
            return false;
        }

        var stamp = StampOf(doc.Path);
        return stamp is null || doc.Stamp is null || stamp != doc.Stamp;
    }

    /// <summary>
    /// Gives the tape a new title: the file is written under the new name and the old one
    /// is removed, unless it changed outside HCalc.
    /// </summary>
    public virtual SaveOutcome Rename(TapeDocument doc, string? newTitle)
    {
        var renamed = TapeEditor.WithTitle(doc.Tape, newTitle);
        var currentPath = doc.Path;
        var currentName = currentPath is null ? "" : Path.GetFileName(currentPath);
        var wantedName = TapeNaming.FileNameFor(renamed);

        // The new name is the file's own name (only the casing may differ): there is one file
        // and it keeps its place instead of becoming a "(2)" copy.
        if (currentPath is not null && string.Equals(wantedName, currentName, StringComparison.OrdinalIgnoreCase))
        {
            return string.Equals(wantedName, currentName, StringComparison.Ordinal)
                ? Save(doc with { Tape = renamed })
                : RenameCase(doc, renamed, currentPath, wantedName);
        }

        var newName = TapeNaming.MakeUnique(
            wantedName,
            name => !string.Equals(name, currentName, StringComparison.OrdinalIgnoreCase)
                && File.Exists(Path.Combine(Folder, name)));
        var newPath = Path.Combine(Folder, newName);

        var originalChanged = currentPath is not null
            && File.Exists(currentPath)
            && (doc.Stamp is null || doc.Stamp != StampOf(currentPath));

        var stamp = WriteTo(newPath, renamed);

        if (originalChanged)
        {
            // the file changed outside HCalc: keep it and let the renamed copy stand next to it
            return new SaveOutcome(
                SaveStatus.Conflict,
                doc with { Path = newPath, Tape = renamed, Stamp = stamp },
                null);
        }

        if (currentPath is not null && currentPath != newPath && File.Exists(currentPath))
        {
            var diskStamp = StampOf(currentPath);
            if (doc.Stamp is not null && doc.Stamp == diskStamp)
            {
                File.Delete(currentPath);
            }
        }

        return new SaveOutcome(SaveStatus.Saved, doc with { Path = newPath, Tape = renamed, Stamp = stamp }, null);
    }

    /// <summary>
    /// Renames a file that only changes its casing: the file is parked under a temporary name,
    /// the new one is put in place with the new casing and the parked file is dropped, so that
    /// exactly one file with the new name is left.
    /// </summary>
    private SaveOutcome RenameCase(TapeDocument doc, Tape renamed, string currentPath, string newName)
    {
        var newPath = Path.Combine(Folder, newName);
        var temp = TempPath(newPath);
        var parked = TempPath(currentPath);

        try
        {
            File.WriteAllText(temp, TapeFile.Write(renamed), Utf8NoBom);

            if (File.Exists(currentPath))
            {
                var diskStamp = StampOf(currentPath);
                if (doc.Stamp is null || doc.Stamp != diskStamp)
                {
                    // the file changed outside HCalc: it stays as it is, our version goes next to it
                    return Conflict(doc, temp, currentPath);
                }
            }

            File.Move(currentPath, parked);

            try
            {
                File.Move(temp, newPath, overwrite: false);
            }
            catch
            {
                File.Move(parked, currentPath, overwrite: true);
                throw;
            }

            TryDelete(parked);
        }
        catch
        {
            TryDelete(temp);
            throw;
        }

        return new SaveOutcome(
            SaveStatus.Saved,
            doc with { Path = newPath, Tape = renamed, Stamp = StampOf(newPath) },
            null);
    }

    /// <summary>The tapes in the folder, the most recently changed first.</summary>
    public IReadOnlyList<TapeSummary> List()
    {
        var summaries = new List<TapeSummary>();

        if (!Directory.Exists(Folder))
        {
            return summaries;
        }

        foreach (var file in Directory.EnumerateFiles(Folder, "*.txt"))
        {
            var info = new FileInfo(file);
            if (!info.Exists)
            {
                continue;
            }

            string text;
            try
            {
                text = File.ReadAllText(file);
            }
            catch (IOException)
            {
                continue;
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }

            var tape = TapeFile.Read(text, info.CreationTime);
            if (tape is null)
            {
                continue;
            }

            var final = Evaluator.Final(tape.Lines);
            summaries.Add(new TapeSummary(file, TapeNaming.DisplayName(tape, file), info.LastWriteTime, final.RunningTotal));
        }

        return summaries.OrderByDescending(s => s.Modified).ToList();
    }

    /// <summary>
    /// Writes a recovery copy of a tape (§8.1): the tape plus the name it was meant for.
    /// </summary>
    public void WriteRecoveryFile(string recoveryDir, Guid id, Tape tape, string targetName)
    {
        Directory.CreateDirectory(recoveryDir);

        var content = TapeFile.Write(tape);
        var firstLineEnd = content.IndexOf("\r\n", StringComparison.Ordinal);
        if (firstLineEnd >= 0)
        {
            content = content.Insert(firstLineEnd + 2, $"# Recovery-Target: {targetName}\r\n");
        }

        var path = Path.Combine(recoveryDir, id + ".txt");
        WriteAtomic(path, content, overwrite: true);
    }

    /// <summary>
    /// Moves recovery copies into the tapes folder (§8.1). Nothing is overwritten: a copy
    /// whose target is taken becomes "&lt;name&gt; (recovered).txt".
    /// </summary>
    public IReadOnlyList<string> RecoverFrom(string recoveryDir)
    {
        var recovered = new List<string>();

        if (!Directory.Exists(recoveryDir))
        {
            return recovered;
        }

        foreach (var file in Directory.EnumerateFiles(recoveryDir, "*.txt"))
        {
            string text;
            try
            {
                text = File.ReadAllText(file);
            }
            catch (IOException)
            {
                continue;
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }

            var target = ReadRecoveryTarget(text);
            var name = target.Length > 0 ? target : Path.GetFileName(file);

            if (File.Exists(Path.Combine(Folder, name)))
            {
                var stem = Path.GetFileNameWithoutExtension(name);
                var extension = Path.GetExtension(name);
                name = TapeNaming.MakeUnique(
                    $"{stem} (recovered){extension}",
                    candidate => File.Exists(Path.Combine(Folder, candidate)));
            }

            var destination = Path.Combine(Folder, name);
            var content = RemoveRecoveryTarget(text);

            try
            {
                WriteAtomic(destination, content, overwrite: false);
                File.Delete(file);
                recovered.Add(destination);
            }
            catch (IOException)
            {
                // the folder is not writable: the recovery copy stays where it is
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        return recovered;
    }

    /// <summary>What is known about a file on disk.</summary>
    public static FileStamp? StampOf(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                return null;
            }

            info.Refresh();
            return new FileStamp(info.LastWriteTimeUtc, info.Length);
        }
        catch (IOException)
        {
            return null;
        }
    }

    private SaveOutcome Conflict(TapeDocument doc, string temp, string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        var stamp = Time.GetLocalNow().ToString("yyyy-MM-dd HHmmss", CultureInfo.InvariantCulture);
        var conflictName = TapeNaming.MakeUnique(
            $"{name} (conflict {stamp}).txt",
            candidate => File.Exists(Path.Combine(Folder, candidate)));
        var conflictPath = Path.Combine(Folder, conflictName);

        File.Move(temp, conflictPath, overwrite: false);

        var disk = Load(path);
        if (disk is not null)
        {
            return new SaveOutcome(SaveStatus.Conflict, disk with { Id = doc.Id }, conflictPath);
        }

        return new SaveOutcome(
            SaveStatus.Conflict,
            doc with { Path = conflictPath, Stamp = StampOf(conflictPath) },
            conflictPath);
    }

    private FileStamp? WriteTo(string path, Tape tape)
    {
        WriteAtomic(path, TapeFile.Write(tape), overwrite: false);
        return StampOf(path);
    }

    private void WriteAtomic(string path, string content, bool overwrite)
    {
        var temp = TempPath(path);
        try
        {
            File.WriteAllText(temp, content, Utf8NoBom);
            File.Move(temp, path, overwrite);
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    private string UniqueName(string name)
        => TapeNaming.MakeUnique(name, candidate => File.Exists(Path.Combine(Folder, candidate)));

    private static string TempPath(string path)
    {
        var folder = Path.GetDirectoryName(path) ?? ".";
        return Path.Combine(folder, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
    }

    private static void TryDelete(string path)
    {
        try
        {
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

    private static string ReadRecoveryTarget(string text)
    {
        foreach (var line in text.Split(["\r\n", "\n"], StringSplitOptions.None))
        {
            if (line.StartsWith("# Recovery-Target:", StringComparison.Ordinal))
            {
                return line["# Recovery-Target:".Length..].Trim();
            }
        }

        return "";
    }

    private static string RemoveRecoveryTarget(string text)
    {
        var lines = text.Split(["\r\n", "\n"], StringSplitOptions.None)
            .Where(line => !line.StartsWith("# Recovery-Target:", StringComparison.Ordinal));
        return string.Join("\r\n", lines);
    }
}
