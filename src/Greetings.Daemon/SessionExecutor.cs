// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Core.Results;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal static class SessionExecutor
{
    internal static Result<bool> Exec(Account account, SessionDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(definition);

        var groups = Account.Groups(account.Name, account.GroupId);
        var argv = NativeVector.Create(definition.Arguments);
        var envp = NativeVector.Create(definition.Environment);
        var executable = Marshal.StringToHGlobalAnsi(definition.Command);
        var home = Marshal.StringToHGlobalAnsi(account.Home);
        var groupArray = Marshal.AllocHGlobal(sizeof(uint) * groups.Length);
        for (var index = 0; index < groups.Length; index++)
        {
            Marshal.WriteInt32(groupArray, index * sizeof(uint), unchecked((int)groups[index]));
        }

        try
        {
            if (SetSessionId() < 0)
            {
                return Result<bool>.Failure(new CoreError("session.exec", $"the session could not be created ({Marshal.GetLastPInvokeError()})."));
            }

            if (SetGroupId(account.GroupId) != 0)
            {
                return Result<bool>.Failure(new CoreError("session.exec", $"the account group could not be taken ({Marshal.GetLastPInvokeError()})."));
            }

            if (SetGroups(groups.Length, groupArray) != 0)
            {
                return Result<bool>.Failure(new CoreError("session.exec", $"the account groups could not be taken ({Marshal.GetLastPInvokeError()})."));
            }

            if (SetUserId(account.UserId) != 0 || ChangeDirectory(home) != 0)
            {
                return Result<bool>.Failure(new CoreError("session.exec", $"the account could not be taken ({Marshal.GetLastPInvokeError()})."));
            }

            if (Execute(executable, argv.Pointer, envp.Pointer) != 0)
            {
                return Result<bool>.Failure(new CoreError("session.exec", $"{definition.Command} could not be started ({Marshal.GetLastPInvokeError()})."));
            }

            return Result<bool>.Success(true);
        }
        finally
        {
            argv.Dispose();
            envp.Dispose();
            Marshal.FreeHGlobal(executable);
            Marshal.FreeHGlobal(home);
            Marshal.FreeHGlobal(groupArray);
        }
    }

    [DllImport("libc", EntryPoint = "setsid", SetLastError = true)]
    private static extern int SetSessionId();

    [DllImport("libc", EntryPoint = "setgid", SetLastError = true)]
    private static extern int SetGroupId(uint group);

    [DllImport("libc", EntryPoint = "setgroups", SetLastError = true)]
    private static extern int SetGroups(int count, IntPtr groups);

    [DllImport("libc", EntryPoint = "setuid", SetLastError = true)]
    private static extern int SetUserId(uint user);

    [DllImport("libc", EntryPoint = "chdir", SetLastError = true)]
    private static extern int ChangeDirectory(IntPtr path);

    [DllImport("libc", EntryPoint = "execve", SetLastError = true)]
    private static extern int Execute(IntPtr path, IntPtr arguments, IntPtr environment);
}
