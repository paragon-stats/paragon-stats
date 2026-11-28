namespace ParagonStats.Core.Stats;

/// <summary>
/// The one filter between the command and the console: everything it writes is
/// printable ASCII (docs/style-guides/encoding.md), and anything else becomes
/// '?'. Core sits outside check-encoding's scanned roots, and names and paths
/// come from the user, so the rule is enforced here rather than trusted.
/// </summary>
public static class ConsoleText
{
    public static char Printable(char symbol) => symbol is >= ' ' and <= '~' ? symbol : '?';

    public static string Printable(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return string.Concat(text.Select(Printable));
    }
}
