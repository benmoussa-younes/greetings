// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;

namespace Greetings.Daemon;

public enum DaemonCommand
{
    Run,
    Help,
    Version,
    SelfTest,
}

public sealed record DaemonOptions
{
    public const string DefaultSocketPath = "/run/greetings/greetings.sock";

    public const string DefaultVtDevice = "/dev/tty1";

    public const string DefaultCardPath = "/dev/dri/card0";

    public const string Usage =
        """
        usage: greetingsd [--socket PATH] [--vt DEVICE] [--card PATH] [--inputs a,b] [--self-test] [--version] [--help]

          --socket PATH  the root-owned socket the greeter connects to (/run/greetings/greetings.sock)
          --vt DEVICE    the virtual terminal the greeter owns (/dev/tty1)
          --card PATH    the DRM card the greeter draws on (/dev/dri/card0)
          --inputs LIST  comma-separated input devices; empty means every /dev/input/event*
          --session PATH the session to start as the account (/usr/bin/gnome-session)
          --session-vt DEVICE  the terminal the user session takes (/dev/tty1)
          --greeter PATH the greeter binary this daemon starts (/usr/lib/greetings/greetings)
          --self-test    run the display-free self-test
          --version      print the version
          --help         print this text
        """;

    public required DaemonCommand Command { get; init; }

    public string SocketPath { get; init; } = DefaultSocketPath;

    public string VtDevice { get; init; } = DefaultVtDevice;

    public string CardPath { get; init; } = DefaultCardPath;

    public IReadOnlyList<string> Inputs { get; init; } = [];

    public string SocketGroup { get; init; } = "greetings";

    public string SessionCommand { get; init; } = "/usr/bin/gnome-session";

    public string SessionVtDevice { get; init; } = DefaultVtDevice;

    public string GreeterCommand { get; init; } = "/usr/lib/greetings/greetings";

    public static Result<DaemonOptions> Parse(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        var command = DaemonCommand.Run;
        var socketPath = DefaultSocketPath;
        var vtDevice = DefaultVtDevice;
        var cardPath = DefaultCardPath;
        IReadOnlyList<string> inputs = [];
        var sessionCommand = "/usr/bin/gnome-session";
        var sessionVtDevice = DefaultVtDevice;
        var greeterCommand = "/usr/lib/greetings/greetings";
        for (var index = 0; index < arguments.Count; index++)
        {
            var argument = arguments[index];
            switch (argument)
            {
                case "--help" or "-h":
                    command = DaemonCommand.Help;
                    break;
                case "--version":
                    command = DaemonCommand.Version;
                    break;
                case "--self-test":
                    command = DaemonCommand.SelfTest;
                    break;
                case "--socket" or "--vt" or "--card" or "--inputs" or "--session" or "--session-vt" or "--greeter":
                    if (index + 1 >= arguments.Count || arguments[index + 1].Length == 0)
                    {
                        return Invalid($"{argument} needs a value.");
                    }

                    if (argument == "--socket")
                    {
                        socketPath = arguments[index + 1];
                    }
                    else if (argument == "--vt")
                    {
                        vtDevice = arguments[index + 1];
                    }
                    else if (argument == "--card")
                    {
                        cardPath = arguments[index + 1];
                    }
                    else if (argument == "--session")
                    {
                        sessionCommand = arguments[index + 1];
                    }
                    else if (argument == "--session-vt")
                    {
                        sessionVtDevice = arguments[index + 1];
                    }
                    else if (argument == "--greeter")
                    {
                        greeterCommand = arguments[index + 1];
                    }
                    else
                    {
                        inputs = arguments[index + 1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    }

                    index += 1;
                    break;
                default:
                    return Invalid($"`{argument}` is not an option this daemon knows.");
            }
        }

        return Result<DaemonOptions>.Success(new DaemonOptions
        {
            Command = command,
            SocketPath = socketPath,
            VtDevice = vtDevice,
            CardPath = cardPath,
            Inputs = inputs,
            SessionCommand = sessionCommand,
            SessionVtDevice = sessionVtDevice,
            GreeterCommand = greeterCommand,
        });
    }

    private static Result<DaemonOptions> Invalid(string message) =>
        Result<DaemonOptions>.Failure(new CoreError("daemon.options", message));
}
