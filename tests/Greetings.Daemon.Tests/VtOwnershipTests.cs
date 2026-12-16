// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Greetings.Daemon.Tests;

[SupportedOSPlatform("linux")]
public sealed class VtOwnershipTests
{
    private const int LocalFlagsOffset = 12;

    private const int Echo = 0x00000008;

    private const int EchoNewline = 0x00000040;

    private const int ReadWrite = 2;

    private const int NoControllingTerminal = 256;

    [Fact]
    public void A_console_mode_is_refused_for_a_device_that_is_not_a_terminal()
    {
        Assert.False(VtOwnership.TrySetConsoleMode("/proc/self/status", graphics: true));
    }

    [Fact]
    public void A_console_mode_is_refused_for_a_host_path_that_does_not_exist()
    {
        Assert.False(VtOwnership.TrySetConsoleMode("/srv/absent/tty99", graphics: true));
    }

    [Fact]
    public void Silence_clears_echo_and_echo_newline_on_a_terminal()
    {
        var master = OpenPseudoTerminal(ReadWrite | NoControllingTerminal);
        Assert.True(master >= 0);
        var slave = -1;
        try
        {
            Assert.Equal(0, GrantPseudoTerminal(master));
            Assert.Equal(0, UnlockPseudoTerminal(master));
            var name = Marshal.PtrToStringAnsi(PseudoTerminalName(master));
            Assert.False(string.IsNullOrEmpty(name));
            slave = Open(name!, ReadWrite | NoControllingTerminal);
            Assert.True(slave >= 0);

            var attributes = Marshal.AllocHGlobal(64);
            try
            {
                Marshal.Copy(new byte[64], 0, attributes, 64);
                Assert.Equal(0, GetAttributes(slave, attributes));
                var flags = Marshal.ReadInt32(attributes, LocalFlagsOffset) | Echo | EchoNewline;
                Marshal.WriteInt32(attributes, LocalFlagsOffset, flags);
                Assert.Equal(0, SetAttributes(slave, 0, attributes));

                Assert.True(VtOwnership.Silence(slave));

                Assert.Equal(0, GetAttributes(slave, attributes));
                var silenced = Marshal.ReadInt32(attributes, LocalFlagsOffset);
                Assert.Equal(0, silenced & (Echo | EchoNewline));
            }
            finally
            {
                Marshal.FreeHGlobal(attributes);
            }
        }
        finally
        {
            if (slave >= 0)
            {
                _ = Close(slave);
            }

            _ = Close(master);
        }
    }

    [Fact]
    public void Silence_refuses_a_descriptor_that_is_not_a_terminal()
    {
        Assert.False(VtOwnership.Silence(-1));
    }

    [DllImport("libc", EntryPoint = "posix_openpt", SetLastError = true)]
    private static extern int OpenPseudoTerminal(int flags);

    [DllImport("libc", EntryPoint = "grantpt", SetLastError = true)]
    private static extern int GrantPseudoTerminal(int descriptor);

    [DllImport("libc", EntryPoint = "unlockpt", SetLastError = true)]
    private static extern int UnlockPseudoTerminal(int descriptor);

    [DllImport("libc", EntryPoint = "ptsname", SetLastError = true)]
    private static extern IntPtr PseudoTerminalName(int descriptor);

    [DllImport("libc", EntryPoint = "open", SetLastError = true)]
    private static extern int Open(string path, int flags);

    [DllImport("libc", EntryPoint = "close")]
    private static extern int Close(int descriptor);

    [DllImport("libc", EntryPoint = "tcgetattr", SetLastError = true)]
    private static extern int GetAttributes(int descriptor, IntPtr termios);

    [DllImport("libc", EntryPoint = "tcsetattr", SetLastError = true)]
    private static extern int SetAttributes(int descriptor, int actions, IntPtr termios);
}
