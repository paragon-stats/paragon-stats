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
    /// <paramref name="inner"/>, so nothing written to it reaches the console
    /// unfiltered. A line written with <c>WriteLine</c> is one line: a carriage
    /// return or line feed inside it becomes '?', and only the writer's own
    /// terminator ends it, so a path or a configured value cannot overwrite or
    /// forge a line. <c>Write</c> keeps the line breaks of output the command
    /// composes itself, such as the summary, whose external fields are filtered
    /// where they are interpolated.
    /// </summary>
    public static TextWriter Filter(TextWriter inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        return new FilteringWriter(inner);
    }

    /// <summary>
    /// One inner write per call that writes text - a string, a char, a char
    /// array, a span or a string builder - never one per character: on an
    /// auto-flushed console each write is a system call. The base class's other
    /// overloads (numbers, booleans, objects, format strings) end in the text
    /// overloads below, a value and its terminator possibly as two writes.
    /// Does not own the inner writer: disposing this one leaves it open.
    /// </summary>
    private sealed class FilteringWriter : TextWriter
    {
        private readonly TextWriter _inner;

        public FilteringWriter(TextWriter inner)
            : base(inner.FormatProvider)
        {
            _inner = inner;
            NewLine = inner.NewLine;
        }

        public override Encoding Encoding => _inner.Encoding;

        public override void Write(char value) => Write([value]);

        public override void Write(char[] buffer, int index, int count)
        {
            ArgumentNullException.ThrowIfNull(buffer);
            Write(buffer.AsSpan(index, count));
        }

        public override void Write(string? value) => Write(value.AsSpan());

        public override void Write(ReadOnlySpan<char> buffer) => _inner.Write(Map(buffer, keepLineBreaks: true, string.Empty));

        // The base class writes a builder chunk by chunk through Write, which
        // keeps line breaks: a builder line must be one line like any other.
        public override void Write(StringBuilder? value) => Write(value?.ToString());

        public override void WriteLine(char value) => WriteLine([value]);

        public override void WriteLine(char[]? buffer) => WriteLine(buffer.AsSpan());

        public override void WriteLine(char[] buffer, int index, int count)
        {
            ArgumentNullException.ThrowIfNull(buffer);
            WriteLine(buffer.AsSpan(index, count));
        }

        public override void WriteLine(string? value) => WriteLine(value.AsSpan());

        public override void WriteLine(ReadOnlySpan<char> buffer) => _inner.Write(Map(buffer, keepLineBreaks: false, NewLine));

        public override void WriteLine(StringBuilder? value) => WriteLine(value?.ToString());

        public override Task WriteLineAsync(StringBuilder? value, CancellationToken cancellationToken = default) =>
            _inner.WriteAsync(Map((value?.ToString()).AsSpan(), keepLineBreaks: false, NewLine).AsMemory(), cancellationToken);

        public override void Flush() => _inner.Flush();

        private static string Map(ReadOnlySpan<char> text, bool keepLineBreaks, string ending)
        {
            char[] mapped = new char[text.Length + ending.Length];
            for (int charIndex = 0; charIndex < text.Length; charIndex++)
            {
                mapped[charIndex] = keepLineBreaks && text[charIndex] is '\r' or '\n' ? text[charIndex] : Printable(text[charIndex]);
            }

            ending.CopyTo(0, mapped, text.Length, ending.Length);
            return new string(mapped);
        }
    }
}
