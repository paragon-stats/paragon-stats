using ParagonStats.Core.Stats;

namespace ParagonStats.Core.Tests;

/// <summary>
/// An exception that escapes the command: one line on stderr naming its type,
/// and none of its message, which can hold a machine path.
/// </summary>
public sealed class UnexpectedErrorTests
{
    [Fact]
    public void An_escaped_exception_prints_its_type_only_and_exits_3()
    {
        using StringWriter error = new();
        IOException escaped = new(@"could not read C:\Users\someone\AppData\Roaming\paragon-stats\config.json");

        int exit = UnexpectedError.Report(escaped, error);

        Assert.Equal(3, exit);
        Assert.Equal("unexpected error: IOException" + Environment.NewLine, error.ToString());
    }

    [Fact]
    public void Help_documents_the_exit_code()
    {
        using StringWriter output = new();
        using StringWriter error = new();

        CliRunner.Run(["--help"], output, error);

        Assert.Contains($"  {UnexpectedError.ExitCode}  unexpected error", output.ToString(), StringComparison.Ordinal);
    }
}
