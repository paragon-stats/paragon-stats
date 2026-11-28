using System.Text;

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

    /// <summary>
    /// A writer that applies the filter to every character on its way to
    /// <paramref name="inner"/>, passing line endings through, so nothing written
    /// to it can reach the console unfiltered.
    /// </summary>
    public static TextWriter Filter(TextWriter inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        return new FilteringWriter(inner);
    }

    /// <summary>Does not own the inner writer: disposing this one leaves it open.</summary>
    private sealed class FilteringWriter(TextWriter inner) : TextWriter(inner.FormatProvider)
    {
        public override Encoding Encoding => inner.Encoding;

        public override void Write(char value) => inner.Write(value is '\r' or '\n' ? value : Printable(value));

        public override void Flush() => inner.Flush();
    }
}
