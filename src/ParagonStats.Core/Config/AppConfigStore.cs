using System.Text.Json;

using ParagonStats.Core.Logging;

namespace ParagonStats.Core.Config;

/// <summary>
/// The saved game-client location (operator directive: manual on first
/// launch, re-validated every launch, re-prompted when the directory check
/// fails). A missing or malformed file reads as first launch, never throws.
/// </summary>
public sealed class AppConfigStore
{
    private readonly string _path;

    public AppConfigStore(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        _path = path;
    }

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
        // One fixed name, so a file a failed save leaves behind is overwritten by
        // the next save from any run. Two runs saving at once cannot move a half
        // file: the writer holds it open without delete sharing until it is
        // complete, so a move meanwhile fails and that run warns instead.
        string temporary = _path + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            using (FileStream stream = new(temporary, FileMode.Create, FileAccess.Write, FileShare.Read))
            {
                JsonSerializer.Serialize(stream, new AppConfig { GameRoot = Path.GetFullPath(gameRoot) }, AppConfigContext.Default.AppConfig);

                // On disk before the move, so a power loss cannot leave a renamed but empty file.
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporary, _path, overwrite: true);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Discard(temporary);
            return false;
        }
    }

    /// <summary>Removes a temporary file, tolerating one that another process holds: the save has already failed and says so.</summary>
    private static void Discard(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Left behind for the next save to overwrite; failing the run over it would lose the replay.
        }
    }
}
