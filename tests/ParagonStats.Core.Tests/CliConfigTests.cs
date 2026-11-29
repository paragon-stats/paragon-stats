using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

using ParagonStats.Core.Config;
using ParagonStats.Core.Stats;

namespace ParagonStats.Core.Tests;

/// <summary>Game-location config: first-launch prompt, re-prompt on failed check, explicit path wins; watch loop wiring.</summary>
public sealed class CliConfigTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("ps-config-").FullName;

    private string ConfigPath => Path.Join(_root, "config", "config.json");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string GameRoot(string name = "game")
    {
        string dir = Path.Join(_root, name, "accounts", "acct", "Logs");
        Directory.CreateDirectory(dir);
        File.WriteAllText(
            Path.Join(dir, "chatlog 2026-08-31.txt"),
            "2026-08-31 08:00:00 Welcome to City of Heroes, Nova!\n2026-08-31 08:10:00 You gain 10 experience.\n");
        return Path.Join(_root, name);
    }

    [Fact]
    public void Store_round_trips_and_treats_missing_or_malformed_as_first_launch()
    {
        AppConfigStore store = new(ConfigPath);
        Assert.Null(store.LoadGameRoot()); // missing file

        Assert.True(store.TrySaveGameRoot(@"C:\Games\Homecoming"));
        Assert.Equal(@"C:\Games\Homecoming", store.LoadGameRoot());

        File.WriteAllText(ConfigPath, "{not json");
        Assert.Null(store.LoadGameRoot()); // malformed = first launch, never throws
    }

    [Fact]
    public void A_config_file_holding_an_unknown_member_reads_as_first_launch()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
        File.WriteAllText(ConfigPath, """{"GameRoot":"C:/Games/Homecoming","Extra":1}""");

        Assert.Null(new AppConfigStore(ConfigPath).LoadGameRoot());
    }

    [Fact]
    public void A_location_holding_a_quote_written_as_verify_binary_writes_it_reads_back_unchanged()
    {
        const string location = @"C:\Games\Home ""coming""";
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
        File.WriteAllText(ConfigPath, new JsonObject { ["GameRoot"] = location }.ToJsonString());

        Assert.Equal(location, new AppConfigStore(ConfigPath).LoadGameRoot());
    }

    [Fact]
    public void Store_saves_a_relative_location_as_an_absolute_path()
    {
        // Stored as typed, a relative path resolves against whatever folder the
        // next run happens to start in.
        AppConfigStore store = new(ConfigPath);

        Assert.True(store.TrySaveGameRoot(Path.Join("relative", "game")));

        string? saved = store.LoadGameRoot();
        Assert.True(Path.IsPathFullyQualified(saved!), saved);
        Assert.Equal(Path.GetFullPath(Path.Join("relative", "game")), saved);
    }

    [Fact]
    public void A_failed_save_leaves_the_previous_file_intact()
    {
        AppConfigStore store = new(ConfigPath);
        Assert.True(store.TrySaveGameRoot(@"C:\Games\Previous"));

        // The new content cannot be written: a directory sits where this save's
        // temporary file goes. A save that wrote the target in place would have
        // replaced the previous location (or, interrupted, truncated it). The
        // directory is not the save's own, so it is left alone.
        string temporary = ConfigPath + ".fixed.tmp";
        Directory.CreateDirectory(temporary);
        Assert.False(new AppConfigStore(ConfigPath, () => temporary).TrySaveGameRoot(@"C:\Games\Lost"));
        Assert.Equal(@"C:\Games\Previous", store.LoadGameRoot());
        Assert.True(Directory.Exists(temporary));
        Directory.Delete(temporary);

        // The new content is written but cannot be moved over a target that a
        // reader holds open: the previous file is whole, and the temporary file
        // is not left beside it.
        using (new FileStream(ConfigPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.False(store.TrySaveGameRoot(@"C:\Games\Lost"));
        }

        Assert.Equal(@"C:\Games\Previous", store.LoadGameRoot());
        Assert.Equal([ConfigPath], Directory.GetFiles(Path.GetDirectoryName(ConfigPath)!));
    }

    [Fact]
    public void A_save_whose_temporary_file_cannot_be_removed_still_reports_failure_rather_than_throwing()
    {
        AppConfigStore store = new(ConfigPath);
        Assert.True(store.TrySaveGameRoot(@"C:\Games\Previous"));

        // Another process (a scanner, say) holds a file at the name this save
        // would use. The save must still answer false, so the run warns and goes
        // on, and it must not delete a file it did not create.
        string temporary = ConfigPath + ".fixed.tmp";
        File.WriteAllText(temporary, string.Empty);
        using (new FileStream(temporary, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            Assert.False(new AppConfigStore(ConfigPath, () => temporary).TrySaveGameRoot(@"C:\Games\Lost"));
        }

        Assert.Equal(@"C:\Games\Previous", store.LoadGameRoot());
        Assert.True(File.Exists(temporary));
    }

    [Fact]
    public void A_read_only_leftover_never_blocks_a_save()
    {
        // The fixed name an earlier build used, and this store's own pattern,
        // both read-only: each save writes a name of its own, so neither is in
        // the way.
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
        string[] leftovers = [ConfigPath + ".tmp", ConfigPath + ".1-fresh.tmp"];
        foreach (string leftover in leftovers)
        {
            File.WriteAllText(leftover, "{}");
            File.SetAttributes(leftover, FileAttributes.ReadOnly);
        }

        AppConfigStore store = new(ConfigPath);
        Assert.True(store.TrySaveGameRoot(@"C:\Games\First"));
        Assert.True(store.TrySaveGameRoot(@"C:\Games\Second"));
        Assert.Equal(@"C:\Games\Second", store.LoadGameRoot());

        foreach (string leftover in leftovers)
        {
            File.SetAttributes(leftover, FileAttributes.Normal);
        }
    }

    [Fact]
    public void A_successful_save_sweeps_old_leftovers_and_leaves_fresh_ones_and_its_result_never_depends_on_the_sweep()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
        string old = ConfigPath + ".1-" + Guid.NewGuid().ToString("N") + ".tmp";
        string held = ConfigPath + ".2-" + Guid.NewGuid().ToString("N") + ".tmp";
        string fresh = ConfigPath + ".3-" + Guid.NewGuid().ToString("N") + ".tmp";
        string foreign = ConfigPath + ".backup.tmp"; // matches the folder pattern, but not a name this store writes
        foreach (string leftover in new[] { old, held, fresh, foreign })
        {
            File.WriteAllText(leftover, "{}");
        }

        File.SetAttributes(old, FileAttributes.ReadOnly);
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddHours(-2));
        File.SetLastWriteTimeUtc(held, DateTime.UtcNow.AddHours(-2));
        File.SetLastWriteTimeUtc(foreign, DateTime.UtcNow.AddHours(-2));

        // One old leftover cannot be deleted: the save still succeeds.
        using (new FileStream(held, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.True(new AppConfigStore(ConfigPath).TrySaveGameRoot(@"C:\Games\Swept"));
        }

        Assert.False(File.Exists(old)); // old, read-only: swept
        Assert.True(File.Exists(held)); // old but held: left, the save unaffected
        Assert.True(File.Exists(fresh)); // possibly a rival run's live file: never touched
        Assert.True(File.Exists(foreign)); // old, but not the store's own: never touched
        Assert.Equal(@"C:\Games\Swept", new AppConfigStore(ConfigPath).LoadGameRoot());

        // A sweep that cannot even list the folder is ignored too.
        AppConfigStore.SweepStaleTemporaries(Path.Join(_root, "gone", "config.json"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("C:\\Games\0Homecoming")]
    public void A_location_the_path_apis_reject_fails_the_save_and_leaves_no_file(string gameRoot)
    {
        Assert.False(new AppConfigStore(ConfigPath).TrySaveGameRoot(gameRoot));
        Assert.False(Directory.Exists(Path.GetDirectoryName(ConfigPath)!)); // not even the folder
    }

    [Fact]
    public void A_configuration_path_without_a_folder_fails_the_save_rather_than_throwing()
    {
        // PARAGON_STATS_CONFIG=config.json reaches the store as given.
        Assert.False(new AppConfigStore("config.json").TrySaveGameRoot(@"C:\Games\Homecoming"));
        Assert.False(File.Exists("config.json"));
    }

    [Fact]
    public void Resolve_accepts_game_root_or_accounts_shaped_dir_and_rejects_the_rest()
    {
        string game = GameRoot();
        Assert.Equal(Path.Join(game, "accounts"), AppConfigStore.ResolveAccountsDir(game));
        Assert.Equal(Path.Join(game, "accounts"), AppConfigStore.ResolveAccountsDir(Path.Join(game, "accounts")));
        Assert.Null(AppConfigStore.ResolveAccountsDir(Path.Join(_root, "nope")));

        string empty = Path.Join(_root, "empty");
        Directory.CreateDirectory(empty);
        Assert.Null(AppConfigStore.ResolveAccountsDir(empty)); // exists but no Logs shape
    }

    [Fact]
    public void First_launch_prompts_saves_and_replays()
    {
        string game = GameRoot();
        using StringWriter output = new();
        using StringWriter error = new();
        using StringReader input = new(game + Environment.NewLine);

        int exit = CliRunner.Run([], output, error, new CliEnvironment { Input = input, ConfigPath = ConfigPath });

        Assert.Equal(0, exit);
        Assert.Contains("First launch", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("Nova", output.ToString(), StringComparison.Ordinal);
        Assert.Equal(game, new AppConfigStore(ConfigPath).LoadGameRoot()); // persisted
    }

    [Fact]
    public void Saved_location_is_reused_without_prompting()
    {
        string game = GameRoot();
        new AppConfigStore(ConfigPath).TrySaveGameRoot(game);
        using StringWriter output = new();
        using StringWriter error = new();

        int exit = CliRunner.Run([], output, error, new CliEnvironment { ConfigPath = ConfigPath });

        Assert.Equal(0, exit);
        Assert.DoesNotContain("enter the Homecoming install location", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("Nova", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Failed_directory_check_reprompts_for_a_new_location()
    {
        string game = GameRoot();
        new AppConfigStore(ConfigPath).TrySaveGameRoot(Path.Join(_root, "unplugged-drive"));
        using StringWriter output = new();
        using StringWriter error = new();
        using StringReader input = new(game + Environment.NewLine);

        int exit = CliRunner.Run([], output, error, new CliEnvironment { Input = input, ConfigPath = ConfigPath });

        Assert.Equal(0, exit);
        Assert.Contains("Saved game location has no chatlogs", output.ToString(), StringComparison.Ordinal);
        Assert.Equal(game, new AppConfigStore(ConfigPath).LoadGameRoot()); // refreshed
    }

    [Fact]
    public void No_input_on_first_launch_fails_cleanly()
    {
        using StringWriter output = new();
        using StringWriter error = new();

        int exit = CliRunner.Run([], output, error, new CliEnvironment { ConfigPath = ConfigPath });

        Assert.Equal(1, exit);
        Assert.Contains("no game location provided", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Explicit_path_wins_and_refreshes_the_saved_value()
    {
        string first = GameRoot("first");
        string second = GameRoot("second");
        AppConfigStore store = new(ConfigPath);
        store.TrySaveGameRoot(first);
        using StringWriter output = new();
        using StringWriter error = new();

        int exit = CliRunner.Run([second], output, error, new CliEnvironment { ConfigPath = ConfigPath });

        Assert.Equal(0, exit);
        Assert.Equal(second, store.LoadGameRoot());
    }

    [Fact]
    public void Watch_renders_live_rates_and_prints_final_summary_on_cancel()
    {
        string game = GameRoot();
        using StringWriter output = new();
        using StringWriter error = new();
        using CancellationTokenSource cancellation = new();
        int ticks = 0;

        int exit = CliRunner.Run(["--watch", game], output, error, new CliEnvironment
        {
            ConfigPath = ConfigPath,
            Token = cancellation.Token,
            Sleep = _ =>
            {
                if (++ticks >= 2)
                {
                    cancellation.Cancel();
                }
            },
        });

        Assert.Equal(0, exit);
        string text = output.ToString();
        Assert.Contains("Nova: xp 10", text, StringComparison.Ordinal); // live line with rates
        Assert.Contains("/hr)", text, StringComparison.Ordinal);
        Assert.Contains("sessions 1", text, StringComparison.Ordinal); // final summary
    }

    [Fact]
    public void Watch_sums_all_boxes_into_a_combined_farm_line()
    {
        // The operator's multibox use case: influence gain across every box
        // at once - one line per box plus the combined total.
        string game = GameRoot();
        string second = Path.Join(game, "accounts", "acct2", "Logs");
        Directory.CreateDirectory(second);
        File.WriteAllText(
            Path.Join(second, "chatlog 2026-08-31.txt"),
            "2026-08-31 08:00:00 Welcome to City of Heroes, Luna!\n2026-08-31 08:10:00 You gain 20 influence.\n");
        using StringWriter output = new();
        using StringWriter error = new();
        using CancellationTokenSource cancellation = new();
        int ticks = 0;

        int exit = CliRunner.Run(["--watch", game], output, error, new CliEnvironment
        {
            ConfigPath = ConfigPath,
            Token = cancellation.Token,
            Sleep = _ =>
            {
                if (++ticks >= 2)
                {
                    cancellation.Cancel();
                }
            },
        });

        Assert.Equal(0, exit);
        string text = output.ToString();
        Assert.Contains("Nova:", text, StringComparison.Ordinal);
        Assert.Contains("Luna:", text, StringComparison.Ordinal);
        Assert.Contains("[all 2 boxes] xp 10 (60/hr) | inf 20 (120/hr)", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Watch_closes_sessions_when_the_client_process_exits()
    {
        string game = GameRoot();
        using StringWriter output = new();
        using StringWriter error = new();
        using CancellationTokenSource cancellation = new();
        int ticks = 0;

        int exit = CliRunner.Run(["--watch", game], output, error, new CliEnvironment
        {
            ConfigPath = ConfigPath,
            Token = cancellation.Token,
            ClientRunning = () => ticks < 1, // client exits after the first tick
            Sleep = _ =>
            {
                if (++ticks >= 3)
                {
                    cancellation.Cancel();
                }
            },
        });

        Assert.Equal(0, exit);
        Assert.Contains("sessions 1", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Watch_surfaces_unreadable_files_in_the_final_summary()
    {
        string game = GameRoot();
        string locked = Path.Join(game, "accounts", "acct", "Logs", "chatlog 2026-08-30.txt");
        File.WriteAllText(locked, "2026-08-30 08:00:00 locked\n");
        using FileStream locker = new(locked, FileMode.Open, FileAccess.Write, FileShare.None);
        using StringWriter output = new();
        using StringWriter error = new();
        using CancellationTokenSource cancellation = new();
        int ticks = 0;

        int exit = CliRunner.Run(["--watch", game], output, error, new CliEnvironment
        {
            ConfigPath = ConfigPath,
            Token = cancellation.Token,
            Sleep = _ =>
            {
                if (++ticks >= 2)
                {
                    cancellation.Cancel();
                }
            },
        });

        Assert.Equal(0, exit);
        Assert.Contains("watching ", output.ToString(), StringComparison.Ordinal); // startup acknowledgment
        Assert.Contains("skipped (unreadable)", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Watch_rejects_a_file_target_and_two_positionals_are_usage()
    {
        string game = GameRoot();
        string file = Directory.GetFiles(game, "chatlog*.txt", SearchOption.AllDirectories)[0];
        using StringWriter output = new();
        using StringWriter error = new();

        // A file target for --watch is bad usage (exit 2), not "no chatlogs" (exit 1).
        Assert.Equal(2, CliRunner.Run(["--watch", file], output, error, new CliEnvironment { ConfigPath = ConfigPath }));
        Assert.Contains("--watch needs a directory", error.ToString(), StringComparison.Ordinal);
        Assert.Empty(output.ToString());

        Assert.Equal(2, CliRunner.Run(["a", "b"], output, error, new CliEnvironment { ConfigPath = ConfigPath }));
        Assert.Contains("usage:", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Default_environment_carries_real_production_wiring()
    {
        CliEnvironment env = new();
        Assert.True(env.ClientRunning()); // safe default: never force-close sessions
        env.Sleep(1); // the real Thread.Sleep
        Assert.EndsWith(Path.Join("paragon-stats", "config.json"), env.ConfigPath, StringComparison.Ordinal);
        Assert.Null(env.Input);
    }

    [Fact]
    public void Production_environment_wires_console_and_the_process_check()
    {
        using CancellationTokenSource cancellation = new();
        CliEnvironment env = CliEnvironment.Production(cancellation.Token);

        Assert.NotNull(env.Input);
        Assert.Equal(cancellation.Token, env.Token);

        // The probes' ANSWERS are not assertable here: they report whether a
        // game client is running on THIS machine, so an assertion on the answer
        // passes in CI and fails on a developer's box the moment they play.
        //
        // Three attempts at asserting something else have now failed, and the
        // record is worth keeping because each looked correct:
        //
        //   Assert.NotNull(env.ClientRunning)          - both are non-nullable
        //     properties with non-null defaults, so it passed with the wiring
        //     deleted outright.
        //   Assert.False(env.ClientCount() > 0 && !env.ClientRunning())
        //     - `&&` short-circuits, so a zero count meant ClientRunning was
        //     never invoked at all.
        //   Assert.False(count > 0 && !running), the same with locals
        //     - invokes both, but on a machine with no game the count is zero
        //     and the conjunction is false whatever the other probe says.
        //     Mutation-testing broke the live probe, then deleted the wiring
        //     entirely, and this assertion passed both times. Worse, the two
        //     probes take SEPARATE process snapshots milliseconds apart, so
        //     "they cannot disagree" was never true: churning the game process
        //     reproduced count=1 with running=false in 5 runs out of 30.
        //
        // So the answers are only invoked, not judged, and the comment no
        // longer pretends otherwise.
        //
        // Stated plainly because the temptation is to imply more: NOTHING here
        // proves the client-probe wiring is present. Its forced values (true,
        // 0) are byte-identical to the property defaults, and its unforced
        // answers depend on whether the maintainer is playing, so no assertion
        // can separate "wired" from "defaulted" without becoming
        // machine-dependent. Deleting that wiring outright is caught only by
        // the compiler, and only incidentally. The behaviour behind it IS
        // tested, directly and deterministically, by injecting a process list
        // into RunningClients and ClientProcessRunning below; what is untested
        // is the one line that connects them, and that is the honest limit.
        // WindowSize and ReadKey are different - production and default differ
        // there, so those assertions do prove their wiring.
        Assert.True(env.ClientCount() >= 0);
        Assert.Null(Record.Exception(() => env.ClientRunning()));

        // The found-and-dispose path, deterministic on every machine: this
        // test process is always a real running process.
        string self = System.Diagnostics.Process.GetCurrentProcess().ProcessName;
        Assert.True(CliEnvironment.AnyRunning(System.Diagnostics.Process.GetProcessesByName(self)));
        Assert.False(CliEnvironment.AnyRunning([]));
    }

    [Fact]
    public void The_client_count_reports_what_is_running_and_says_nothing_when_it_cannot_tell()
    {
        // This test process is always a real running process, so the
        // found-and-dispose path is deterministic on every machine.
        string self = System.Diagnostics.Process.GetCurrentProcess().ProcessName;
        Assert.True(CliEnvironment.RunningClients(() => System.Diagnostics.Process.GetProcessesByName(self)) > 0);
        Assert.Equal(0, CliEnvironment.RunningClients(static () => []));

        // Unsure reads as "nothing to say", never as an accusation that a box
        // is misconfigured: the count only ever drives a message (#252).
        Assert.Equal(0, CliEnvironment.RunningClients(static () => throw new InvalidOperationException()));
    }

    [Fact]
    public void The_production_wiring_is_invoked_not_merely_assigned()
    {
        // These are all lambdas. Coverage marks the line covered the instant
        // the assignment runs, so a body nobody calls is invisible to the gate.
        // Calling them is the only thing that proves they do anything.
        //
        // Related to, but NOT the same as, the --help that shipped missing for
        // four releases: that one was invisible because no test ran the
        // published artifact at all, which is what verify-binary now covers.
        // Same family - production paths nothing executes - different
        // mechanism, and worth keeping straight so nobody expects the coverage
        // gate to catch the artifact-level case.
        using CancellationTokenSource cancellation = new();
        CliEnvironment forced = CliEnvironment.Production("1", cancellation.Token);
        CliEnvironment live = CliEnvironment.Production(forceTui: null, cancellation.Token);

        // The golden frames are 120x12 and TuiHost reserves the last row for the
        // shell's cursor, so a forced run has to report one row more than it
        // paints. Pinned here because a golden that follows the CI runner's
        // window is not a golden.
        Assert.Equal((120, 13), forced.WindowSize());

        // "Falls back to the 120x12 strip when there is no console to ask" - the
        // answer varies with the host, so what is asserted is that it always
        // returns a usable grid rather than a zero or a throw.
        (int width, int height) = live.WindowSize();
        Assert.True(width > 0 && height > 0);

        // A forced run replays a fixture, so the client it models is present:
        // were the stop authority to report otherwise it would close every
        // session and the golden live frame could never show one open.
        Assert.True(forced.ClientRunning());

        // Console.KeyAvailable throws outright when stdin is redirected, which
        // it is under any test host. The guard is the whole point.
        Assert.Null(Record.Exception(() => live.ReadKey()));
    }

    [Fact]
    public void The_default_key_reader_reports_no_keypress_rather_than_blocking()
    {
        // The last member of the same defect class this PR exists to close:
        // `ReadKey`'s default is a lambda whose body nothing invoked, so its
        // line read covered while the body never ran. The contract is that a
        // default environment reports "nobody typed" - the readout has to keep
        // repainting while no key is waiting, so a null here is what lets the
        // clock advance on screen.
        Assert.Null(new CliEnvironment().ReadKey());
    }

    [Fact]
    public void A_forced_run_reads_keys_from_the_pipe_and_treats_end_of_input_as_quit()
    {
        // Stated contract: "Keys are then read from stdin, and end-of-input
        // quits - so piping nothing renders one frame and exits."
        using CancellationTokenSource cancellation = new();
        CliEnvironment forced = CliEnvironment.Production("1", cancellation.Token);

        TextReader original = Console.In;
        try
        {
            Console.SetIn(TextReader.Null);
            Assert.Equal('q', forced.ReadKey());
        }
        finally
        {
            Console.SetIn(original);
        }
    }

    [Fact]
    public void A_forced_run_pins_the_client_count_so_a_golden_never_depends_on_what_else_is_open()
    {
        // Same reason the window size is pinned on a forced run: whether an
        // unrelated process happens to be running must not decide what a golden
        // frame says. Zero means the notice can never fire while replaying a
        // fixture.
        using CancellationTokenSource cancellation = new();

        Assert.Equal(0, CliEnvironment.Production("1", cancellation.Token).ClientCount());
    }

    [Fact]
    public void Typed_invalid_location_reprompts_with_the_typed_path()
    {
        // First launch, user typos a path: the re-prompt names what THEY
        // typed, never claiming it was a saved config value.
        string game = GameRoot();
        string typo = Path.Join(_root, "typo");
        using StringWriter output = new();
        using StringWriter error = new();
        using StringReader input = new(typo + Environment.NewLine + game + Environment.NewLine);

        int exit = CliRunner.Run([], output, error, new CliEnvironment { Input = input, ConfigPath = ConfigPath });

        Assert.Equal(0, exit);
        Assert.Contains($"No chatlogs found at {typo}", output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Saved game location", output.ToString(), StringComparison.Ordinal);
        Assert.Equal(game, new AppConfigStore(ConfigPath).LoadGameRoot());
    }

    [Fact]
    public void The_console_filter_passes_line_endings_and_replaces_everything_else_unprintable()
    {
        using StringWriter inner = new();
        using TextWriter filtered = ConsoleText.Filter(inner);

        filtered.Write("caf\u00e9\t");
        filtered.Write('\u2014');
        filtered.WriteLine("ok");
        filtered.Write(['x', '\u00ff'], 0, 2);

        // A written line is one line: a break inside it is not the writer's own.
        filtered.WriteLine("reading x\rFAKE\nline");

        // Composed multi-line output (the summary) keeps the breaks it intends.
        filtered.Write("one\ntwo\r\n");
        filtered.Flush();

        Assert.Equal("caf???ok" + Environment.NewLine + "x?" + "reading x?FAKE?line" + Environment.NewLine + "one\ntwo\r\n", inner.ToString());
        Assert.Equal(inner.Encoding, filtered.Encoding);
    }

    [Fact]
    public void The_console_filter_makes_one_inner_write_per_call_and_keeps_the_inner_line_ending()
    {
        using CountingWriter inner = new() { NewLine = "\n" };
        using TextWriter filtered = ConsoleText.Filter(inner);

        filtered.Write("caf\u00e9");
        filtered.Write(['a', '\u00ff', 'b'], 1, 2);
        filtered.Write("span\t".AsSpan());
        filtered.WriteLine("line");
        filtered.WriteLine("span".AsSpan());
        filtered.WriteLine();
        filtered.WriteLine('\r');
        char[] pair = ['a', '\n']; // an array, so the char[] overload runs rather than the span one
        filtered.WriteLine(pair);
        filtered.WriteLine(['-', 'b', '\r'], 1, 2);
        filtered.Write('\n');
        filtered.Write("\U0001F600"); // a surrogate pair is two unprintable chars

        Assert.Equal("\n", filtered.NewLine);
        Assert.Equal("caf??bspan?line\nspan\n\n?\na?\nb?\n\n??", inner.ToString());
        Assert.Equal(0, inner.CharWrites);
    }

    [Fact]
    public void The_console_filter_treats_a_string_builder_line_like_any_other_line()
    {
        using CountingWriter inner = new() { NewLine = "\n" };
        using TextWriter filtered = ConsoleText.Filter(inner);

        filtered.WriteLine(new StringBuilder("a\rb"));
        filtered.Write(new StringBuilder("e\nf")); // composed output keeps its breaks

        Assert.Equal("a?b\ne\nf", inner.ToString());
        Assert.Equal(0, inner.CharWrites);
    }

    [Fact]
    public async Task The_console_filter_treats_an_async_string_builder_line_like_any_other_line()
    {
        await using CountingWriter inner = new() { NewLine = "\n" };
        await using TextWriter filtered = ConsoleText.Filter(inner);

        await filtered.WriteLineAsync(new StringBuilder("c\nd"), TestContext.Current.CancellationToken);
        await filtered.WriteLineAsync((StringBuilder?)null, TestContext.Current.CancellationToken);

        Assert.Equal("c?d\n\n", inner.ToString());
        Assert.Equal(0, inner.CharWrites);
    }

    [Fact]
    public void A_non_ascii_path_reaches_the_banner_errors_and_prompts_as_printable_ascii()
    {
        // docs/style-guides/encoding.md: everything written to a console is
        // printable ASCII, and a path is the one thing the user types into it.
        string game = GameRoot("H\u00e9ros");
        using StringWriter banner = new();
        using StringWriter bannerError = new();
        Assert.Equal(0, CliRunner.Run([game], banner, bannerError, new CliEnvironment { ConfigPath = ConfigPath }));
        Assert.Contains("H?ros", banner.ToString(), StringComparison.Ordinal);

        using StringWriter failure = new();
        using StringWriter failureError = new();
        Assert.Equal(1, CliRunner.Run([Path.Join(_root, "n\u00e9ant")], failure, failureError, new CliEnvironment { ConfigPath = ConfigPath }));
        Assert.Contains("n?ant", failureError.ToString(), StringComparison.Ordinal);

        new AppConfigStore(ConfigPath).TrySaveGameRoot(Path.Join(_root, "d\u00e9plac\u00e9"));
        using StringWriter prompt = new();
        using StringWriter promptError = new();
        Assert.Equal(1, CliRunner.Run([], prompt, promptError, new CliEnvironment { ConfigPath = ConfigPath }));
        Assert.Contains("d?plac?", prompt.ToString(), StringComparison.Ordinal);

        foreach (string text in new[] { banner.ToString(), bannerError.ToString(), failure.ToString(), failureError.ToString(), prompt.ToString(), promptError.ToString() })
        {
            Assert.All(text, static symbol => Assert.True(symbol is (>= ' ' and <= '~') or '\r' or '\n', $"U+{(int)symbol:X4}"));
        }
    }

    [Theory]
    [InlineData("\r")]
    [InlineData("\n")]
    public void A_line_break_inside_a_path_or_option_never_reaches_the_console(string lineBreak)
    {
        // A carriage return would overwrite the line on screen and a line feed
        // would forge a new one. Windows refuses both in a file name, so no real
        // directory carries one into the banner; the option, the not-found error
        // and a configured location can.
        string forged = "x" + lineBreak + "FAKE";
        using StringWriter optionOutput = new();
        using StringWriter optionError = new();
        Assert.Equal(2, CliRunner.Run(["--" + forged], optionOutput, optionError, new CliEnvironment { ConfigPath = ConfigPath }));
        Assert.Contains("unknown option: --x?FAKE", optionError.ToString(), StringComparison.Ordinal);

        using StringWriter missingOutput = new();
        using StringWriter missingError = new();
        Assert.Equal(1, CliRunner.Run([Path.Join(_root, forged)], missingOutput, missingError, new CliEnvironment { ConfigPath = ConfigPath }));
        Assert.Contains("x?FAKE", missingError.ToString(), StringComparison.Ordinal);

        new AppConfigStore(ConfigPath).TrySaveGameRoot(Path.Join(_root, forged));
        using StringWriter prompt = new();
        using StringWriter promptError = new();
        Assert.Equal(1, CliRunner.Run([], prompt, promptError, new CliEnvironment { ConfigPath = ConfigPath }));
        Assert.Contains("x?FAKE)", prompt.ToString(), StringComparison.Ordinal);

        foreach (string text in new[] { optionOutput.ToString(), optionError.ToString(), missingOutput.ToString(), missingError.ToString(), prompt.ToString(), promptError.ToString() })
        {
            Assert.All(text.Split(Environment.NewLine), static line => Assert.False(line.Contains('\r', StringComparison.Ordinal) || line.Contains('\n', StringComparison.Ordinal), line));
        }
    }

    [Fact]
    public void Unwritable_config_location_warns_and_continues()
    {
        string blocker = Path.Join(_root, "blocker");
        File.WriteAllText(blocker, "a file where the config directory should be");
        string configPath = Path.Join(blocker, "nested", "config.json");
        Assert.False(new AppConfigStore(configPath).TrySaveGameRoot(@"C:\anything"));

        string game = GameRoot();
        using StringWriter output = new();
        using StringWriter error = new();

        int exit = CliRunner.Run([game], output, error, new CliEnvironment { ConfigPath = configPath });

        Assert.Equal(0, exit); // the replay still runs
        Assert.Contains("could not save the game location", error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("could not save", output.ToString(), StringComparison.Ordinal);
    }

    /// <summary>Counts single-character writes: on a console each can be a separate write.</summary>
    private sealed class CountingWriter : StringWriter
    {
        public CountingWriter()
            : base(CultureInfo.InvariantCulture)
        {
        }

        public int CharWrites { get; private set; }

        public override void Write(char value)
        {
            CharWrites++;
            base.Write(value);
        }
    }
}
