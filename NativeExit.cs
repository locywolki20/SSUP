using System;
using System.Runtime.InteropServices;

namespace MaxiCodeDecoder;

internal static class NativeExit
{
    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll")]
    private static extern bool TerminateProcess(IntPtr hProcess, uint exitCode);

    /// <summary>Ends the process right away with the given exit code (no managed shutdown handlers).</summary>
    public static void Terminate(int code)
    {
        TerminateProcess(GetCurrentProcess(), unchecked((uint)code));
        Environment.Exit(code);
    }
}
