// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Core.Results;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal static class SessionExecutor
{
    private const int CloseOnExec = 0x80000;

    private const int Interrupted = 4;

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
            var error = Switch(account, groups.Length, executable, argv.Pointer, envp.Pointer, home, groupArray);
            return error == 0
                ? Result<bool>.Success(true)
                : Result<bool>.Failure(new CoreError("session.exec", $"{definition.Command} could not be started ({error})."));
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

    internal static Result<int> Start(Account account, SessionDefinition definition)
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

        var descriptors = new[] { -1, -1 };
        var errorBuffer = Marshal.AllocHGlobal(sizeof(int));
        try
        {
            if (Pipe(descriptors, CloseOnExec) != 0)
            {
                return Result<int>.Failure(new CoreError("session.exec", $"the session pipe could not be created ({Marshal.GetLastPInvokeError()})."));
            }

            var process = Fork();
            if (process < 0)
            {
                return Result<int>.Failure(new CoreError("session.exec", $"the session could not be created ({Marshal.GetLastPInvokeError()})."));
            }

            if (process == 0)
            {
                _ = Close(descriptors[0]);
                var error = Switch(account, groups.Length, executable, argv.Pointer, envp.Pointer, home, groupArray);
                Marshal.WriteInt32(errorBuffer, error);
                _ = Write(descriptors[1], errorBuffer, sizeof(int));
                _ = Close(descriptors[1]);
                ExitNow(127);
            }

            _ = Close(descriptors[1]);
            descriptors[1] = -1;
            var reported = Read(descriptors[0], errorBuffer, sizeof(int));
            while (reported < 0 && Marshal.GetLastPInvokeError() == Interrupted)
            {
                reported = Read(descriptors[0], errorBuffer, sizeof(int));
            }

            _ = Close(descriptors[0]);
            descriptors[0] = -1;
            if (reported > 0)
            {
                var error = Marshal.ReadInt32(errorBuffer);
                _ = Wait(process);
                return Result<int>.Failure(new CoreError("session.exec", $"{definition.Command} could not be started ({error})."));
            }

            return Result<int>.Success(process);
        }
        finally
        {
            if (descriptors[0] >= 0)
            {
                _ = Close(descriptors[0]);
            }

            if (descriptors[1] >= 0)
            {
                _ = Close(descriptors[1]);
            }

            argv.Dispose();
            envp.Dispose();
            Marshal.FreeHGlobal(executable);
            Marshal.FreeHGlobal(home);
            Marshal.FreeHGlobal(groupArray);
            Marshal.FreeHGlobal(errorBuffer);
        }
    }

    internal static int Wait(int process)
    {
        while (true)
        {
            var waited = WaitFor(process, out var status, 0);
            if (waited >= 0)
            {
                return status;
            }

            if (Marshal.GetLastPInvokeError() != Interrupted)
            {
                return -1;
            }
        }
    }

    internal static int ExitCode(int status)
    {
        if (status < 0)
        {
            return 1;
        }

        var signal = status & 0x7f;
        return signal == 0 ? (status >> 8) & 0xff : 128 + signal;
    }

    private static int Switch(Account account, int groupCount, IntPtr executable, IntPtr arguments, IntPtr environment, IntPtr home, IntPtr groups)
    {
        if (SetSessionId() < 0)
        {
            return Marshal.GetLastPInvokeError();
        }

        if (SetGroupId(account.GroupId) != 0)
        {
            return Marshal.GetLastPInvokeError();
        }

        if (SetGroups(groupCount, groups) != 0)
        {
            return Marshal.GetLastPInvokeError();
        }

        if (SetUserId(account.UserId) != 0 || ChangeDirectory(home) != 0)
        {
            return Marshal.GetLastPInvokeError();
        }

        return Execute(executable, arguments, environment) == 0 ? 0 : Marshal.GetLastPInvokeError();
    }

    [DllImport("libc", EntryPoint = "pipe2", SetLastError = true)]
    private static extern int Pipe(int[] descriptors, int flags);

    [DllImport("libc", EntryPoint = "fork", SetLastError = true)]
    private static extern int Fork();

    [DllImport("libc", EntryPoint = "read", SetLastError = true)]
    private static extern nint Read(int descriptor, IntPtr buffer, nuint count);

    [DllImport("libc", EntryPoint = "write", SetLastError = true)]
    private static extern nint Write(int descriptor, IntPtr buffer, nuint count);

    [DllImport("libc", EntryPoint = "close")]
    private static extern int Close(int descriptor);

    [DllImport("libc", EntryPoint = "_exit")]
    private static extern void ExitNow(int status);

    [DllImport("libc", EntryPoint = "waitpid", SetLastError = true)]
    private static extern int WaitFor(int process, out int status, int options);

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
