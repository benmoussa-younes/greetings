// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.LinuxFramebuffer;
using Avalonia.LinuxFramebuffer.Output;
using Avalonia.Media;
using Core.Platform.Linux;
using Core.UI.Hosting;
using Greetings.App.Input;
using Greetings.Core.Adapters;
using Greetings.Core.Control;
using Greetings.Core.Greetd;
using System.Net.Sockets;
using System.Text;

namespace Greetings.App;

internal static class Program
{
    internal const string ApplicationId = "greetings";

    internal const string Vendor = "benmoussa";

    internal const string Application = "greetings";

    public static string Version { get; } = ReadVersion();

    internal static long StartedTicks { get; } = Environment.TickCount64;

    internal static long ElapsedMilliseconds => Environment.TickCount64 - StartedTicks;

    internal static CoreHost? Host { get; private set; }

    internal static DrmGreeter? Drm { get; set; }

    internal static Socket? GrantSocket { get; set; }

    internal static KeyboardBackend? Keyboard { get; set; }

    internal static PointerBackend? Pointer { get; set; }

    private const int InputResumeGrace = 250;

    internal static void ResumeInput(long at)
    {
        var boundary = at + InputResumeGrace;
        Keyboard?.Resume(boundary);
        Pointer?.Resume(boundary);
    }

    private static readonly Color Backdrop = Color.FromRgb(0x04, 0x1F, 0x16);

    private static string ReadVersion()
    {
        var version = typeof(Program).Assembly.GetName().Version;
        return version is null ? "0.0.0" : $"{version.Major}.{version.Minor}.{version.Build}";
    }

    [STAThread]
    public static int Main(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        if (args.Contains("--self-test", StringComparer.Ordinal))
        {
            return SelfTest.Run(Console.Out);
        }

        if (args.Contains("--claim-vt", StringComparer.Ordinal) ||
            args.Contains("--release-vt", StringComparer.Ordinal) ||
            args.Contains("--vt-mode", StringComparer.Ordinal))
        {
            return RunVtMode(args);
        }

        if (args.Contains(AuthDiagnostic.Flag, StringComparer.Ordinal))
        {
            return AuthDiagnostic.Run(args, Console.Out);
        }

        if (args.Contains("--help", StringComparer.Ordinal) || args.Contains("-h", StringComparer.Ordinal))
        {
            PrintUsage();
            return 0;
        }

        if (args.Contains("--version", StringComparer.Ordinal))
        {
            Console.WriteLine($"Greetings {Version}");
            Console.WriteLine("Copyright (C) 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>");
            Console.WriteLine("License GPL-3.0-or-later: GNU GPL v3 or later <https://www.gnu.org/licenses/gpl-3.0.html>.");
            Console.WriteLine("This is free software: you may change and redistribute it. There is NO WARRANTY.");
            return 0;
        }

        var created = CoreHost.Create(HostOptions());
        if (created.TryGetError(out var hostError))
        {
            Console.Error.WriteLine($"greetings: {hostError.Message}");
            return 1;
        }

        var host = created.Value;
        Host = host;

        try
        {
            if (!host.TryStart())
            {
                Console.Error.WriteLine("greetings: the application host did not start.");
                return 1;
            }

            if (TryReadDevices(args, out var devicesSocket))
            {
                return RunDevices(args, devicesSocket);
            }

            if (TryReadDrm(args, out var card, out var events))
            {
                return AppBuilder.Configure<App>()
                    .UseSkia()
                    .UseHarfBuzz()
                    .WithInterFont()
                    .StartLinuxDrm(args, card, 1.0, InputFor(events));
            }

            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            Host = null;
            Drm?.Dispose();
            host.ShutdownAsync().AsTask().GetAwaiter().GetResult();
        }

        return 0;
    }

    internal static DrmOutputOptions OutputOptions() => new()
    {
        UsePartialPresentation = true,
        InitialBufferSwappingColor = Backdrop,
    };

    internal static bool TryReadDevices(string[] arguments, out string socketPath)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        socketPath = string.Empty;
        var index = Array.IndexOf(arguments, "--devices");
        if (index < 0)
        {
            return false;
        }

        socketPath = index + 1 < arguments.Length ? arguments[index + 1] : "/run/greetings/greetings.sock";
        return true;
    }

    private static int RunDevices(string[] arguments, string socketPath)
    {
        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            socket.Connect(new UnixDomainSocketEndPoint(socketPath));
        }
        catch (SocketException exception)
        {
            Console.Error.WriteLine($"greetings: the daemon socket {socketPath} is unreachable ({exception.SocketErrorCode}).");
            return 1;
        }

        var (descriptors, payload) = UnixFdPassing.Receive(socket, 4096);
        var decoded = DeviceGrant.Decode(Encoding.UTF8.GetString(payload));
        if (decoded.TryGetError(out var error))
        {
            Console.Error.WriteLine($"greetings: {error.Code}: {error.Message}");
            return 1;
        }

        Environment.SetEnvironmentVariable(GreetdEndpoints.SocketVariable, GreetdEndpoints.ProtocolSocketFor(socketPath));
        Environment.SetEnvironmentVariable(ControlEndpoints.SocketVariable, ControlEndpoints.SocketForDevice(socketPath));
        var grant = decoded.Value;
        if (grant.Card >= descriptors.Length)
        {
            Console.Error.WriteLine("greetings: the grant does not carry the card.");
            return 1;
        }

        var card = new DrmCard(descriptors[grant.Card]);
        var output = new DrmOutput(card, false, OutputOptions());
        var pointer = new PointerBackend(grant.Devices, () => Drm);
        var keyboard = new KeyboardBackend(grant.Devices, () => Drm?.View);
        var input = new CompositeInputBackend(pointer, keyboard);

        GrantSocket = socket;
        Pointer = pointer;
        Keyboard = keyboard;
        try
        {
            return AppBuilder.Configure<App>()
                .UseSkia()
                .UseHarfBuzz()
                .WithInterFont()
                .With(new LinuxFramebufferPlatformOptions { Fps = 60, ShouldRenderOnUIThread = true })
                .StartLinuxDirect(arguments, output, input);
        }
        finally
        {
            GrantSocket = null;
            Pointer = null;
            Keyboard = null;
        }
    }

    internal static void SendFramePresented()
    {
        var socket = GrantSocket;
        if (socket is null)
        {
            return;
        }

        var frame = GreetdProtocol.EncodeFramePresented();
        if (frame.TryGetError(out _))
        {
            return;
        }

        try
        {
            _ = socket.Send(frame.Value);
        }
        catch (SocketException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
    }

    internal static bool TryReadDrm(string[] arguments, out string card, out IReadOnlyList<string> events)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        card = "/dev/dri/card0";
        events = [];
        var index = Array.IndexOf(arguments, "--drm");
        if (index < 0)
        {
            return false;
        }

        if (index + 1 < arguments.Length)
        {
            card = arguments[index + 1];
        }

        var eventsIndex = Array.IndexOf(arguments, "--events");
        if (eventsIndex >= 0 && eventsIndex + 1 < arguments.Length)
        {
            events = arguments[eventsIndex + 1]
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        return true;
    }

    private static PointerBackend InputFor(IReadOnlyList<string> events) =>
        new(events, () => Drm);

    private static int RunVtMode(string[] arguments)
    {
        var flag = arguments.FirstOrDefault(argument => argument is "--claim-vt" or "--release-vt" or "--vt-mode");
        if (flag is null)
        {
            Console.Error.WriteLine("usage: greetings <--claim-vt|--release-vt|--vt-mode> <device>");
            return 2;
        }

        var index = Array.IndexOf(arguments, flag);
        if (index + 1 >= arguments.Length)
        {
            Console.Error.WriteLine($"usage: greetings {flag} <device>");
            return 2;
        }

        var device = arguments[index + 1];
        return flag switch
        {
            "--claim-vt" => VtConsole.Claim(device),
            "--release-vt" => VtConsole.Release(device),
            _ => VtConsole.Query(device),
        };
    }

    internal static WaylandPlatformOptions WaylandOptions() => new() { AppId = ApplicationId };

    public static AppBuilder BuildAvaloniaApp() =>
        CoreAppBuilder.Configure<App>(ApplicationId)
            .With(WaylandOptions());

    internal static void PrintUsage()
    {
        Console.WriteLine("Greetings");
        Console.WriteLine();
        Console.WriteLine("Usage:");
        Console.WriteLine("  greetings            start the greeter");
        Console.WriteLine("  greetings --self-test  run the display-free self-test");
        Console.WriteLine("  greetings --diagnose-auth <account> [--socket <path>]  trace one greetd exchange");
        Console.WriteLine("  greetings --claim-vt <device>     keep a virtual terminal in graphics mode");
        Console.WriteLine("  greetings --release-vt <device>   give the text console back");
        Console.WriteLine("  greetings --vt-mode <device>      print the console mode of a virtual terminal");
        Console.WriteLine("  greetings --drm <card> [--events a,b]  draw on DRM/KMS without a compositor");
        Console.WriteLine("  greetings --devices <socket>  take the devices from greetingsd and draw");
        Console.WriteLine("  greetings --version  print the version");
        Console.WriteLine("  greetings --help     print this text");
    }

    private static CoreHostOptions HostOptions() => new(
        Vendor,
        Application,
        SingleInstance: false,
        Platform: LinuxPlatform.Create(new XdgPathResolver()),
        IncludeUserInSingleInstanceName: false);
}
