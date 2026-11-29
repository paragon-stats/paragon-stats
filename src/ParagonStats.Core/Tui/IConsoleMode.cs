namespace ParagonStats.Core.Tui;

/// <summary>
/// The standard output's console mode, read and written by
/// <see cref="VirtualTerminal"/>, so its outcomes are testable without a
/// console that refuses the calls.
/// </summary>
internal interface IConsoleMode
{
    /// <summary>False when standard output is not a console, or the console refuses.</summary>
    bool TryGetMode(out uint mode);

    /// <summary>False when standard output is not a console, or the console refuses.</summary>
    bool TrySetMode(uint mode);
}
