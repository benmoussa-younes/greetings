// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Core.Results;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal sealed class WorkerSpawn
{
    private const int UnixStream = 1;

    private const int CloseOnExec = 0x80000;

    private const int SpawnAttributesSize = 1024;

    private const int SignalSetSize = 128;

    internal readonly record struct Pair(int Parent, int Child);

    internal static Result<Pair> SocketPair()
    {
        var descriptors = new int[2];
        if (CreatePair(1, UnixStream | CloseOnExec, 0, descriptors) != 0)
        {
            return Result<Pair>.Failure(new CoreError("worker.socketpair", $"socketpair failed ({Marshal.GetLastPInvokeError()})."));
        }

        return Result<Pair>.Success(new Pair(descriptors[0], descriptors[1]));
    }

    internal static Result<int> Spawn(string path, IReadOnlyList<string> arguments, int passedDescriptor, int passedAs, IReadOnlyList<string>? environment = null)
    {
        var actions = Marshal.AllocHGlobal(256);
        var attributes = Marshal.AllocHGlobal(SpawnAttributesSize);
        var emptyMask = Marshal.AllocHGlobal(SignalSetSize);
        var vectors = new List<string> { path };
        vectors.AddRange(arguments);
        var argv = NativeVector.Create(vectors);
        var envp = NativeVector.Create(environment ?? []);
        var executable = Marshal.StringToHGlobalAnsi(path);
        try
        {
            if (FileActionsInit(actions) != 0)
            {
                return Result<int>.Failure(new CoreError("worker.spawn", "the spawn actions could not be created."));
            }

            if (AttributesInit(attributes) != 0)
            {
                _ = FileActionsDestroy(actions);
                return Result<int>.Failure(new CoreError("worker.spawn", "the spawn attributes could not be created."));
            }

            try
            {
                Marshal.Copy(new byte[SignalSetSize], 0, emptyMask, SignalSetSize);
                if (AttributesSignalMask(attributes, emptyMask) != 0)
                {
                    return Result<int>.Failure(new CoreError("worker.spawn", "the child signal mask could not be prepared."));
                }

                if (passedDescriptor >= 0 && FileActionsDup2(actions, passedDescriptor, passedAs) != 0)
                {
                    return Result<int>.Failure(new CoreError("worker.spawn", "the descriptor could not be passed."));
                }

                var spawned = SpawnProcess(out var process, executable, actions, attributes, argv.Pointer, envp.Pointer);
                return spawned == 0
                    ? Result<int>.Success(process)
                    : Result<int>.Failure(new CoreError("worker.spawn", $"posix_spawn failed ({spawned})."));
            }
            finally
            {
                _ = AttributesDestroy(attributes);
                _ = FileActionsDestroy(actions);
            }
        }
        finally
        {
            argv.Dispose();
            envp.Dispose();
            Marshal.FreeHGlobal(executable);
            Marshal.FreeHGlobal(actions);
            Marshal.FreeHGlobal(attributes);
            Marshal.FreeHGlobal(emptyMask);
        }
    }

    internal static int Run(string path, IReadOnlyList<string> arguments)
    {
        var spawned = Spawn(path, arguments, -1, -1);
        if (spawned.TryGetError(out _))
        {
            return -1;
        }

        return WaitFor(spawned.Value, out var status, 0) < 0 ? -1 : status;
    }

    [DllImport("libc", EntryPoint = "waitpid")]
    private static extern int WaitFor(int process, out int status, int options);

    [DllImport("libc", EntryPoint = "socketpair", SetLastError = true)]
    private static extern int CreatePair(int domain, int type, int protocol, int[] descriptors);

    [DllImport("libc", EntryPoint = "posix_spawn_file_actions_init")]
    private static extern int FileActionsInit(IntPtr actions);

    [DllImport("libc", EntryPoint = "posix_spawn_file_actions_adddup2")]
    private static extern int FileActionsDup2(IntPtr actions, int descriptor, int target);

    [DllImport("libc", EntryPoint = "posix_spawn_file_actions_destroy")]
    private static extern int FileActionsDestroy(IntPtr actions);

    [DllImport("libc", EntryPoint = "posix_spawnattr_init")]
    private static extern int AttributesInit(IntPtr attributes);

    [DllImport("libc", EntryPoint = "posix_spawnattr_destroy")]
    private static extern int AttributesDestroy(IntPtr attributes);

    [DllImport("libc", EntryPoint = "posix_spawnattr_setsigmask")]
    private static extern int AttributesSignalMask(IntPtr attributes, IntPtr mask);

    [DllImport("libc", EntryPoint = "posix_spawn")]
    private static extern int SpawnProcess(out int process, IntPtr path, IntPtr actions, IntPtr attributes, IntPtr arguments, IntPtr environment);
}
