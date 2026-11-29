using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

using ParagonStats.Core.Logging;

namespace ParagonStats.Core.Config;

/// <summary>
/// The saved game-client location (operator directive: manual on first
/// launch, re-validated every launch, re-prompted when the directory check
/// fails). A missing or malformed file reads as first launch, never throws.
/// </summary>
public sealed partial class AppConfigStore
{
    private const string TemporarySuffix = ".tmp";

    /// <summary>A save takes well under a second; an hour-old temporary file belongs to no save in progress.</summary>
    private static readonly TimeSpan StaleAfter = TimeSpan.FromHours(1);

    private readonly string _path;
    private readonly Func<string> _temporaryName;

    public AppConfigStore(string path)
        : this(path, () => string.Create(CultureInfo.InvariantCulture, $"{path}.{Environment.ProcessId}-{Guid.NewGuid():N}{TemporarySuffix}"))
    {
    }

    /// <summary>Lets a test choose the temporary file's name; production uses a unique one per save.</summary>
    internal AppConfigStore(string path, Func<string> temporaryName)
    {
        ArgumentNullException.ThrowIfNull(path);
        _path = path;
        _temporaryName = temporaryName;
    }

    /// <summary>The middle of a temporary name this store writes: the process id, a dash, 32 hex digits.</summary>
    [GeneratedRegex(@"^[0-9]+-[0-9a-f]{32}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex OwnTemporaryMiddle { get; }

    /// <summary>
    /// The directory check: a root is valid when it (or its accounts child)
    /// holds at least one chatlog under a Logs directory - the shape the
    /// game actually writes.
    /// </summary>
    public static string? ResolveAccountsDir(string gameRoot)
    {
        if (string.IsNullOrWhiteSpace(gameRoot) || !Directory.Exists(gameRoot))
        {
            return null;
        }

        string accountsChild = Path.Join(gameRoot, "accounts");
        if (Qualifies(accountsChild))
        {
            return accountsChild;
        }

        return Qualifies(gameRoot) ? gameRoot : null;

        static bool Qualifies(string candidate) =>
            Directory.Exists(candidate) && ChatLogTree.EnumerateLogs(candidate).Count > 0;
    }

    public string? LoadGameRoot()
    {
        try
        {
            return JsonSerializer.Deserialize(File.ReadAllText(_path), AppConfigContext.Default.AppConfig)?.GameRoot;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Saves the location as an absolute path, so the next run finds it from
    /// any folder. Written beside the target and moved over it, so an
    /// interrupted write never leaves a truncated file. False when the config
    /// location is unwritable - the caller warns; the run continues.
    /// </summary>
    public bool TrySaveGameRoot(string gameRoot)
    {
        // Each save writes a file of its own beside the target - the process id
        // and a random part, ending in the one suffix the sweep recognises - so
        // no leftover and no other run's save can stand in its way. A failed
        // save deletes only the file it created; the sweep after a successful
        // one deletes only old files in exactly the shape this store writes.
        // The file is created new and held without sharing until it is
        // complete; Windows, the only platform the tool ships for, enforces
        // that, so no other process can open, move or delete it half-written,
        // and only a whole file is moved into place. Paths the path APIs reject
        // fail the save before any file or folder is created.
        string temporary = _temporaryName();
        bool created = false;
        try
        {
            string absolute = Path.GetFullPath(gameRoot);
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            using (FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                JsonSerializer.Serialize(stream, new AppConfig { GameRoot = absolute }, AppConfigContext.Default.AppConfig);

                // On disk before the move, so a power loss cannot leave a renamed but empty file.
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporary, _path, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            if (created)
            {
                TryDelete(temporary);
            }

            return false;
        }

        SweepStaleTemporaries(_path);
        return true;
    }

    /// <summary>
    /// After a successful save, deletes this store's temporary files that were
    /// last written more than <see cref="StaleAfter"/> ago: files a failed save
    /// could not remove, each holding a game location. A younger one may be
    /// another run's save in progress and is never touched. Best effort: every
    /// failure is ignored, and none changes the save's result.
    /// </summary>
    internal static void SweepStaleTemporaries(string path)
    {
        try
        {
            DateTime cutoff = DateTime.UtcNow - StaleAfter;
            string target = Path.GetFileName(path);
            IEnumerable<string> stale = Directory.EnumerateFiles(Path.GetDirectoryName(path)!, target + ".*" + TemporarySuffix)
                .Where(leftover => IsOwnTemporary(target, Path.GetFileName(leftover)) && File.GetLastWriteTimeUtc(leftover) < cutoff);
            foreach (string leftover in stale)
            {
                TryDelete(leftover);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The folder could not be listed; leftovers wait for the next save.
        }
    }

    /// <summary>
    /// True only for a name this store writes: the target's name, a dot, the
    /// process id, a dash, 32 hex digits and the suffix. The folder pattern
    /// also matches files the store never wrote, such as a backup someone named
    /// "config.json.backup.tmp", and those are left alone.
    /// </summary>
    private static bool IsOwnTemporary(string target, string candidate)
    {
        int middle = target.Length + 1;
        int length = candidate.Length - middle - TemporarySuffix.Length;
        return length > 0
            && candidate.StartsWith(target + ".", StringComparison.OrdinalIgnoreCase)
            && candidate.EndsWith(TemporarySuffix, StringComparison.OrdinalIgnoreCase)
            && OwnTemporaryMiddle.IsMatch(candidate.AsSpan(middle, length));
    }

    /// <summary>Deletes a file, read-only or not, tolerating one another process holds.</summary>
    private static void TryDelete(string path)
    {
        try
        {
            File.SetAttributes(path, FileAttributes.Normal);
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Left for a later sweep; failing the run over it would lose the replay.
        }
    }
}
