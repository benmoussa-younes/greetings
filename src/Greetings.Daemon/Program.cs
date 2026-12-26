// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Greetings.Daemon;

internal static class Program
{
    private static readonly TimeSpan LogoutLockSettleDelay = TimeSpan.FromMilliseconds(1000);
    internal static string Version { get; } = ReadVersion();

    private static string ReadVersion()
    {
        var version = typeof(Program).Assembly.GetName().Version;
        return version is null ? "0.0.0" : $"{version.Major}.{version.Minor}.{version.Build}";
    }

    public static int Main(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        var logout = Array.IndexOf(args, "--session-logout");
        if (logout >= 0)
        {
            return logout + 1 < args.Length ? SessionLogout.Run(args[logout + 1]) : 2;
        }

        var worker = Array.IndexOf(args, "--session-worker");
        if (worker >= 0)
        {
            return worker + 3 < args.Length
                ? SessionWorker.Run(args[worker + 1], args[worker + 2], args[worker + 3])
                : 2;
        }

        var greeter = Array.IndexOf(args, "--greeter-launch");
        if (greeter >= 0)
        {
            return RunGreeterLaunch(args, greeter);
        }

        var parsed = DaemonOptions.Parse(args);
        if (parsed.TryGetError(out var error))
        {
            Console.Error.WriteLine($"greetingsd: {error.Message}");
            Console.Error.WriteLine(DaemonOptions.Usage);
            return 2;
        }

        var options = parsed.Value;
        return options.Command switch
        {
            DaemonCommand.Help => Print(DaemonOptions.Usage),
            DaemonCommand.Version => Print($"Greetings daemon {Version}"),
            DaemonCommand.SelfTest => SelfTest(),
            _ => Run(options),
        };
    }

    private static int RunGreeterLaunch(string[] args, int index)
    {
        if (index + 4 >= args.Length || args[index + 3] != "--" || args[index + 1].Length == 0 || args[index + 2].Length == 0)
        {
            return 2;
        }

        if (!NativeChild.IsRoot())
        {
            Console.Error.WriteLine("greetingsd: the greeter launcher needs root to change account.");
            return 127;
        }

        var user = args[index + 1];
        var command = args[index + 2];
        var account = Account.Lookup(user);
        if (account.TryGetError(out var accountError))
        {
            Console.Error.WriteLine($"greetingsd: {accountError.Code}: {accountError.Message}");
            return 127;
        }

        var environment = new List<string>();
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            if (entry.Key is string key && entry.Value is string value)
            {
                environment.Add($"{key}={value}");
            }
        }

        environment.Sort(StringComparer.Ordinal);
        var arguments = new List<string> { command };
        for (var position = index + 4; position < args.Length; position++)
        {
            arguments.Add(args[position]);
        }

        var executed = SessionExecutor.Exec(account.Value, new SessionDefinition(command, arguments, environment));
        if (executed.TryGetError(out var error))
        {
            Console.Error.WriteLine($"greetingsd: {error.Code}: {error.Message}");
        }

        return 127;
    }

    private static int Print(string text)
    {
        Console.WriteLine(text);
        return 0;
    }

    private static int SelfTest()
    {
        var parsed = DaemonOptions.Parse(["--socket", "/run/greetings/test.sock", "--vt", "/dev/tty1"]);
        if (parsed.TryGetError(out var error) || parsed.Value.SocketPath != "/run/greetings/test.sock")
        {
            Console.Error.WriteLine($"greetingsd: options self-test failed ({error?.Message ?? "wrong socket"}).");
            return 1;
        }

        var refused = DaemonOptions.Parse(["--socket"]);
        if (!refused.IsFailure)
        {
            Console.Error.WriteLine("greetingsd: options self-test accepted a flag without a value.");
            return 1;
        }

        Console.WriteLine("SELF-TEST PASS");
        return 0;
    }

    [SupportedOSPlatform("linux")]
    private static int Run(DaemonOptions options)
    {
        if (!VtSignalPump.EnsureMasked())
        {
            Console.Error.WriteLine("greetingsd: the VT signal mask is unavailable.");
            return 1;
        }

        using var shutdown = new CancellationTokenSource();
        using var sigterm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, OnStop);
        using var sigint = PosixSignalRegistration.Create(PosixSignal.SIGINT, OnStop);

        var grants = OpenGrants(options);
        if (grants is null)
        {
            return 1;
        }

        var factory = new WorkerSessionHost(options.SessionCommand);
        using var loop = new LoginLoop(options, grants, factory);
        loop.SleepPending = LogindSleep.IsPending;
        loop.ShutdownPending = LogindSleep.IsShuttingDown;
        GdmVerifierServer? verifier = null;
        GdmManagerService? manager = null;
        SleepLogout? sleepLogout = null;
        try
        {
            var exit = loop.Run(shutdown.Token, () =>
            {
                verifier = GdmVerifierServer.TryStart(() => loop.SessionUser, factory, user => loop.Unlock(user), LogindSleep.IsPending);
                manager = verifier is null ? null : GdmManagerService.TryStart(verifier.Address, () => loop.SessionUser, ScheduleLogout);
                sleepLogout = SleepLogout.TryStart(() => loop.SessionUser, ScheduleLogout);
            });
            shutdown.Cancel();
            return exit;
        }
        finally
        {
            sleepLogout?.Dispose();
            manager?.Dispose();
            verifier?.Dispose();
        }

        void OnStop(PosixSignalContext context)
        {
            ArgumentNullException.ThrowIfNull(context);
            context.Cancel = true;
            shutdown.Cancel();
        }
    }

    private static bool ScheduleLogout(string user) => SessionLogout.Schedule(user, LogoutLockSettleDelay);

    [SupportedOSPlatform("linux")]
    private static DeviceGrantService? OpenGrants(DaemonOptions options)
    {
        var inputs = options.Inputs.Count > 0 ? options.Inputs : EnumerateInputs();
        return new DeviceGrantService(options.CardPath, inputs, options.VtDevice);
    }

    private static string[] EnumerateInputs() =>
        Directory.Exists("/dev/input")
            ? Directory.GetFiles("/dev/input", "event*").Order(StringComparer.Ordinal).ToArray()
            : [];
}
