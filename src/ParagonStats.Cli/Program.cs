using ParagonStats.Core.Stats;

// An exception that escapes prints one line and exits 3, never a stack trace with machine paths.
AppDomain.CurrentDomain.UnhandledException += static (_, eventArgs) =>
    Environment.Exit(UnexpectedError.Report(eventArgs.ExceptionObject, Console.Error));

using CancellationTokenSource cancellation = new();
Console.CancelKeyPress += (_, eventArgs) =>
{
    // First Ctrl+C: graceful (watch prints its final summary). Second: kill.
    eventArgs.Cancel = !cancellation.IsCancellationRequested;
    cancellation.Cancel();
};

return CliRunner.Run(args, Console.Out, Console.Error, CliEnvironment.Production(cancellation.Token));
