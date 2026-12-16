// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal static class UnixOwnership
{
    internal static uint GroupId(string name)
    {
        var entry = GetGroupByName(name);
        if (entry == IntPtr.Zero)
        {
            return 0;
        }

        try
        {
            return Marshal.PtrToStructure<GroupEntry>(entry).Gid;
        }
        finally
        {
            EndGroup();
        }
    }

    internal static bool TryGiveGroup(string path, uint group)
    {
        if (group == 0)
        {
            return false;
        }

        return ChangeOwnership(path, uint.MaxValue, group) == 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GroupEntry
    {
        public IntPtr Name;

        public IntPtr Password;

        public uint Gid;

        public IntPtr Members;
    }

    [DllImport("libc", EntryPoint = "getgrnam")]
    private static extern IntPtr GetGroupByName(string name);

    [DllImport("libc", EntryPoint = "endgrent")]
    private static extern void EndGroup();

    [DllImport("libc", EntryPoint = "chown", SetLastError = true)]
    private static extern int ChangeOwnership(string path, uint owner, uint group);
}
