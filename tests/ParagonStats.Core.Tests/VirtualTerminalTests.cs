using ParagonStats.Core.Tui;

namespace ParagonStats.Core.Tests;

/// <summary>
/// Both outcomes of switching on escape sequences: enabled, so the text UI may
/// paint ANSI, and every failure, which falls back to plain text. The outcomes are
/// driven through a scripted console; the real Kernel32Console success path of
/// SetConsoleMode is never asserted, because the console in CI is redirected.
/// </summary>
public sealed class VirtualTerminalTests
{
    private const uint Enabled = 0x0004;

    [Fact]
    public void A_console_with_escapes_on_is_left_alone()
    {
        ScriptedConsole console = new() { Mode = 0x0003 | Enabled };

        Assert.True(VirtualTerminal.TryEnable(console));
        Assert.Null(console.Written);
    }

    [Fact]
    public void A_console_with_escapes_off_gets_them_on_and_keeps_its_other_flags()
    {
        ScriptedConsole console = new() { Mode = 0x0003 };

        Assert.True(VirtualTerminal.TryEnable(console));
        Assert.Equal(0x0003 | Enabled, console.Written);
    }

    [Fact]
    public void A_console_that_refuses_the_new_mode_falls_back_to_plain_text()
    {
        ScriptedConsole console = new() { Mode = 0x0003, Writes = false };

        Assert.False(VirtualTerminal.TryEnable(console));
        Assert.Equal(0x0003 | Enabled, console.Written);
    }

    [Fact]
    public void Output_that_is_not_a_console_falls_back_to_plain_text()
    {
        ScriptedConsole console = new() { Reads = false };

        Assert.False(VirtualTerminal.TryEnable(console));
        Assert.Null(console.Written);
    }

    [Theory]
    [InlineData(typeof(DllNotFoundException))]
    [InlineData(typeof(EntryPointNotFoundException))]
    public void A_host_without_the_console_calls_falls_back_to_plain_text(Type missing)
    {
        ScriptedConsole console = new() { Failure = missing == typeof(DllNotFoundException) ? new DllNotFoundException() : new EntryPointNotFoundException() };

        Assert.False(VirtualTerminal.TryEnable(console));
    }

    [Fact]
    public void The_windows_console_reads_and_writes_the_mode_it_was_given()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "the console calls are Windows only");
        if (OperatingSystem.IsWindows())
        {
            Kernel32Console kernel = new();

            // Writes back what it read, so a test run on a real console leaves it as it was;
            // under redirected output both calls fail.
            bool read = kernel.TryGetMode(out uint mode);
            Assert.Equal(read, kernel.TrySetMode(mode));
            Assert.Equal(VirtualTerminal.TryEnable(kernel), VirtualTerminal.TryEnable());
        }
    }

    private sealed class ScriptedConsole : IConsoleMode
    {
        public uint Mode { get; init; }

        public bool Reads { get; init; } = true;

        public bool Writes { get; init; } = true;

        public Exception? Failure { get; init; }

        public uint? Written { get; private set; }

        public bool TryGetMode(out uint mode)
        {
            if (Failure is not null)
            {
                throw Failure;
            }

            mode = Mode;
            return Reads;
        }

        public bool TrySetMode(uint mode)
        {
            Written = mode;
            return Writes;
        }
    }
}
