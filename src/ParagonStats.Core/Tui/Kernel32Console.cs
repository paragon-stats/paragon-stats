using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace ParagonStats.Core.Tui;

/// <summary>
/// The Windows console calls that switch on escape-sequence support. There is
/// no managed alternative and the classic console needs them, so this is the
/// repository's one stated exception, recorded in docs/style-guides/csharp.md.
/// The handle is read on every call, so a host without the calls fails inside
/// the caller's handler rather than when this is created.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed partial class Kernel32Console : IConsoleMode
{
    private const int StdOutputHandle = -11;

    public bool TryGetMode(out uint mode)
    {
        nint output = GetStdHandle(StdOutputHandle);
        mode = 0;
        return IsConsole(output) && GetConsoleMode(output, out mode);
    }

    public bool TrySetMode(uint mode)
    {
        nint output = GetStdHandle(StdOutputHandle);
        return IsConsole(output) && SetConsoleMode(output, mode);
    }

    // Zero is no handle and minus one is INVALID_HANDLE_VALUE.
    private static bool IsConsole(nint handle) => handle != 0 && handle != -1;

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint GetStdHandle(int handleKind);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetConsoleMode(nint console, out uint mode);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetConsoleMode(nint console, uint mode);
}
