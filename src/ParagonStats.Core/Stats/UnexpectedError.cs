namespace ParagonStats.Core.Stats;

/// <summary>
/// What the command prints when an exception escapes it: one line naming the
/// exception type, never its message or stack trace, which can hold absolute
/// user paths (docs/style-guides/security.md, rule 3). Program.cs wires it to
/// the unhandled-exception event, so nothing has to catch every exception.
/// </summary>
public static class UnexpectedError
{
    /// <summary>The exit code `--help` documents for an unexpected error.</summary>
    public const int ExitCode = 3;

    public static int Report(object exception, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(exception);
        ArgumentNullException.ThrowIfNull(error);
        error.WriteLine($"unexpected error: {exception.GetType().Name}");
        error.Flush();
        return ExitCode;
    }
}
