// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Core.Results;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal sealed record Account(uint UserId, uint GroupId, string Name, string Home, string Shell)
{
    internal static Result<Account> Lookup(string user)
    {
        ArgumentException.ThrowIfNullOrEmpty(user);

        var entry = Marshal.AllocHGlobal(Marshal.SizeOf<Passwd>());
        var buffer = Marshal.AllocHGlobal(BufferSize);
        try
        {
            var status = GetUserByName(user, entry, buffer, BufferSize, out var result);
            if (status != 0 || result == IntPtr.Zero)
            {
                return Result<Account>.Failure(new CoreError("session.account", $"the account `{user}` was not found."));
            }

            var passwd = Marshal.PtrToStructure<Passwd>(result);
            return Result<Account>.Success(new Account(
                passwd.UserId,
                passwd.GroupId,
                Marshal.PtrToStringAnsi(passwd.Name) ?? user,
                Marshal.PtrToStringAnsi(passwd.Home) ?? "/",
                Marshal.PtrToStringAnsi(passwd.Shell) ?? "/bin/sh"));
        }
        finally
        {
            Marshal.FreeHGlobal(entry);
            Marshal.FreeHGlobal(buffer);
        }
    }

    internal static uint[] Groups(string user, uint primary)
    {
        ArgumentException.ThrowIfNullOrEmpty(user);

        var count = 32;
        for (var attempt = 0; attempt < 4; attempt++)
        {
            var allocated = count;
            var buffer = Marshal.AllocHGlobal(sizeof(uint) * allocated);
            try
            {
                var result = GetGroups(user, primary, buffer, ref count);
                if (result >= 0)
                {
                    var groups = new uint[count];
                    for (var index = 0; index < count; index++)
                    {
                        groups[index] = unchecked((uint)Marshal.ReadInt32(buffer, index * sizeof(uint)));
                    }

                    return groups;
                }

                if (count <= allocated)
                {
                    return [primary];
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        return [primary];
    }

    private const int BufferSize = 16 * 1024;

    [StructLayout(LayoutKind.Sequential)]
    private struct Passwd
    {
        public IntPtr Name;

        public IntPtr Password;

        public uint UserId;

        public uint GroupId;

        public IntPtr Gecos;

        public IntPtr Home;

        public IntPtr Shell;
    }

    [DllImport("libc", EntryPoint = "getpwnam_r")]
    private static extern int GetUserByName(string name, IntPtr entry, IntPtr buffer, nuint length, out IntPtr result);

    [DllImport("libc", EntryPoint = "getgrouplist")]
    private static extern int GetGroups(string user, uint group, IntPtr groups, ref int count);
}
