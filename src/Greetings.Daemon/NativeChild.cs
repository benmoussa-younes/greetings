// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal static class NativeChild
{
    private const int Terminate = 15;

    private const int StopSignal = 19;

    private const int ContinueSignal = 18;

    internal static bool IsRoot() => GetEffectiveUserId() == 0;

    internal static bool Stop(int process)
    {
        var terminated = Kill(process, Terminate);
        var continued = Kill(process, ContinueSignal);
        return terminated || continued;
    }

    internal static bool Pause(int process) => Kill(process, StopSignal);

    internal static bool Continue(int process) => Kill(process, ContinueSignal);

    internal static bool Kill(int process, int signal) => ProcessKill(process, signal) == 0;

    internal static int Wait(int process) => WaitFor(process, out var status, 0) < 0 ? -1 : status;

    internal static bool TryWait(int process, out int status)
    {
        var waited = WaitFor(process, out status, 1);
        return waited == process || Marshal.GetLastPInvokeError() == 10;
    }

    internal static bool Exists(int process) => ProcessKill(process, 0) == 0;

    internal static bool WaitForStop(int process, int timeoutMilliseconds)
    {
        if (process <= 0)
        {
            return true;
        }

        var deadline = Environment.TickCount64 + timeoutMilliseconds;
        while (true)
        {
            string stat;
            try
            {
                stat = File.ReadAllText($"/proc/{process}/stat");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return true;
            }

            var close = stat.LastIndexOf(')');
            if (close >= 0 && close + 2 < stat.Length && (stat[close + 2] == 'T' || stat[close + 2] == 't'))
            {
                return true;
            }

            if (Environment.TickCount64 >= deadline)
            {
                return false;
            }

            Thread.Sleep(1);
        }
    }

    [DllImport("libc", EntryPoint = "geteuid")]
    private static extern uint GetEffectiveUserId();

    [DllImport("libc", EntryPoint = "waitpid", SetLastError = true)]
    private static extern int WaitFor(int process, out int status, int options);

    [DllImport("libc", EntryPoint = "kill")]
    private static extern int ProcessKill(int process, int signal);
}
