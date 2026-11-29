namespace ParagonStats.Core.Tui;

/// <summary>
/// Turns on the console's ANSI interpretation, and reports honestly when it
/// cannot.
/// <para>
/// Windows Terminal and ConPTY have virtual-terminal processing on already.
/// Classic conhost - what `cmd.exe` still gets - has it **off by default**, and
/// .NET does not enable it for you. Painting escapes into that prints literal
/// `ESC[2J` garbage, which is a worse failure than the plain text it replaced,
/// so the text UI only runs when this returns true.
/// </para>
/// </summary>
internal static class VirtualTerminal
{
    private const uint EnableVirtualTerminalProcessing = 0x0004;

    /// <summary>
    /// True when ANSI will be interpreted. Every other terminal this could run
    /// on interprets ANSI already, so only Windows asks the console.
    /// </summary>
    public static bool TryEnable() => !OperatingSystem.IsWindows() || TryEnable(new Kernel32Console());

    /// <summary>
    /// Takes the console calls so every outcome is testable on a host whose
    /// console accepts them. Never throws: a host that refuses every one of
    /// these calls just means plain mode, not a crash on startup.
    /// </summary>
    internal static bool TryEnable(IConsoleMode console)
    {
        ArgumentNullException.ThrowIfNull(console);
        try
        {
            return console.TryGetMode(out uint mode)
                && ((mode & EnableVirtualTerminalProcessing) != 0 || console.TrySetMode(mode | EnableVirtualTerminalProcessing));
        }
        catch (DllNotFoundException)
        {
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            return false;
        }
    }
}
