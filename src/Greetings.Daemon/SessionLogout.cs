// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Tmds.DBus.Protocol;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal static class SessionLogout
{
    private const string Destination = "org.gnome.SessionManager";

    private const string ObjectPath = "/org/gnome/SessionManager";

    private const string Interface = "org.gnome.SessionManager";

    internal const uint LogoutMode = 1;

    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(5);

    internal static bool Request(string user)
    {
        ArgumentException.ThrowIfNullOrEmpty(user);

        if (!NativeChild.IsRoot())
        {
            Console.Error.WriteLine("greetingsd: the session logout requester needs root.");
            return false;
        }

        if (Account.Lookup(user).TryGetError(out var error))
        {
            Console.Error.WriteLine($"greetingsd: the session logout account was not found ({error.Code}).");
            return false;
        }

        var spawned = WorkerSpawn.Spawn("/proc/self/exe", HelperArguments(user), -1, -1);
        if (spawned.TryGetError(out var spawnError))
        {
            Console.Error.WriteLine($"greetingsd: the session logout could not be started ({spawnError.Code}).");
            return false;
        }

        var status = SessionExecutor.Wait(spawned.Value);
        if (SessionExecutor.ExitCode(status) != 0)
        {
            Console.Error.WriteLine($"greetingsd: the session logout helper failed ({SessionExecutor.ExitCode(status)}).");
            return false;
        }

        return true;
    }

    internal static bool Schedule(string user, TimeSpan delay)
    {
        ArgumentException.ThrowIfNullOrEmpty(user);

        if (!NativeChild.IsRoot())
        {
            Console.Error.WriteLine("greetingsd: the session logout scheduler needs root.");
            return false;
        }

        if (Account.Lookup(user).TryGetError(out var error))
        {
            Console.Error.WriteLine($"greetingsd: the session logout account was not found ({error.Code}).");
            return false;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(delay).ConfigureAwait(false);
                if (!Request(user))
                {
                    Console.Error.WriteLine($"greetingsd: the session logout failed for {user}.");
                }
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine($"greetingsd: the session logout failed ({exception.GetType().Name}).");
            }
        });

        return true;
    }

    internal static IReadOnlyList<string> HelperArguments(string user) => ["--session-logout", user];

    internal static string BusAddress(uint userId) => $"unix:path=/run/user/{userId}/bus";

    internal static int Run(string user)
    {
        if (!NativeChild.IsRoot() || user.Length == 0)
        {
            Console.Error.WriteLine("greetingsd: the session logout helper needs root and an account.");
            return 127;
        }

        var lookup = Account.Lookup(user);
        if (lookup.TryGetError(out var error))
        {
            Console.Error.WriteLine($"greetingsd: the session logout account was not found ({error.Code}).");
            return 127;
        }

        var account = lookup.Value;
        var groups = Account.Groups(account.Name, account.GroupId);
        if (!DropPrivileges(account, groups))
        {
            Console.Error.WriteLine("greetingsd: the session logout helper could not change account.");
            return 127;
        }

        try
        {
            using var deadline = new CancellationTokenSource(Budget);
            using var connection = new DBusConnection(BusAddress(account.UserId));
            connection.ConnectAsync().AsTask().WaitAsync(deadline.Token).GetAwaiter().GetResult();
            var writer = connection.GetMessageWriter();
            writer.WriteMethodCallHeader(Destination, ObjectPath, Interface, "Logout", "u", MessageFlags.None);
            writer.WriteUInt32(LogoutMode);
            connection.CallMethodAsync(writer.CreateMessage()).WaitAsync(deadline.Token).GetAwaiter().GetResult();
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"greetingsd: the session logout failed ({exception.GetType().Name}).");
            return 1;
        }
    }

    private static bool DropPrivileges(Account account, uint[] groups)
    {
        var buffer = Marshal.AllocHGlobal(sizeof(uint) * groups.Length);
        var home = Marshal.StringToHGlobalAnsi(account.Home);
        try
        {
            for (var index = 0; index < groups.Length; index++)
            {
                Marshal.WriteInt32(buffer, index * sizeof(uint), unchecked((int)groups[index]));
            }

            return SetGroupId(account.GroupId) == 0 &&
                SetGroups(groups.Length, buffer) == 0 &&
                SetUserId(account.UserId) == 0 &&
                ChangeDirectory(home) == 0;
        }
        finally
        {
            Marshal.FreeHGlobal(home);
            Marshal.FreeHGlobal(buffer);
        }
    }

    [DllImport("libc", EntryPoint = "setgid", SetLastError = true)]
    private static extern int SetGroupId(uint group);

    [DllImport("libc", EntryPoint = "setgroups", SetLastError = true)]
    private static extern int SetGroups(int count, IntPtr groups);

    [DllImport("libc", EntryPoint = "setuid", SetLastError = true)]
    private static extern int SetUserId(uint user);

    [DllImport("libc", EntryPoint = "chdir", SetLastError = true)]
    private static extern int ChangeDirectory(IntPtr path);
}
