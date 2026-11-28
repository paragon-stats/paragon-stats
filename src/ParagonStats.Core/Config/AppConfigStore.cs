using System.Globalization;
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
        string temporary = string.Create(CultureInfo.InvariantCulture, $"{_path}.{Environment.ProcessId}.tmp");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(temporary, JsonSerializer.Serialize(new AppConfig { GameRoot = Path.GetFullPath(gameRoot) }, AppConfigContext.Default.AppConfig));
            File.Move(temporary, _path, overwrite: true);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }

            return false;
        }
    }
}
