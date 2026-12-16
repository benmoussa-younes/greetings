// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Greetings.App.Input;

[SupportedOSPlatform("linux")]
internal static class EvdevClock
{
    internal const nuint SetClockRequest = 0x400445a0;

    internal const int Monotonic = 1;

    internal static int UseMonotonic(int descriptor)
    {
        var clock = Monotonic;
        return Ioctl(descriptor, SetClockRequest, ref clock) == 0 ? 0 : Marshal.GetLastPInvokeError();
    }

    [DllImport("libc", EntryPoint = "ioctl", SetLastError = true)]
    private static extern int Ioctl(int descriptor, nuint request, ref int argument);
}
