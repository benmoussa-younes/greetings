// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Greetings.Daemon;

internal sealed record SessionRequest(
    Account Account,
    string Terminal,
    IReadOnlyList<string> Environment,
    IReadOnlyList<string> PamEnvironment);

internal sealed record SessionDefinition(string Command, IReadOnlyList<string> Arguments, IReadOnlyList<string> Environment)
{
    internal static SessionDefinition For(SessionRequest request, string command)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(command);
        return For(request, [command]);
    }

    internal static SessionDefinition For(SessionRequest request, IReadOnlyList<string> command)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(command);
        if (command.Count == 0 || string.IsNullOrWhiteSpace(command[0]))
        {
            throw new ArgumentException("a session needs a command.", nameof(command));
        }

        var environment = new List<string>();
        Set(environment, $"HOME={request.Account.Home}");
        Set(environment, $"USER={request.Account.Name}");
        Set(environment, $"LOGNAME={request.Account.Name}");
        Set(environment, $"SHELL={request.Account.Shell}");
        Set(environment, $"PATH={DefaultPath}");
        Set(environment, "XDG_SESSION_TYPE=wayland");
        Set(environment, "XDG_SESSION_CLASS=user");
        Set(environment, "XDG_SESSION_DESKTOP=gnome");
        Set(environment, "XDG_CURRENT_DESKTOP=GNOME");
        Set(environment, $"XDG_VTNR={VirtualTerminal(request.Terminal)}");
        foreach (var variable in request.PamEnvironment)
        {
            Set(environment, variable);
        }

        foreach (var variable in request.Environment)
        {
            Set(environment, variable);
        }

        Set(environment, Value(environment, "XDG_SESSION_TYPE") == "x11" ? "GDK_BACKEND=x11" : "GDK_BACKEND=wayland");
        return new SessionDefinition(command[0], command.ToArray(), environment);
    }

    private static string Value(List<string> environment, string name)
    {
        var prefix = name + "=";
        var entry = environment.Find(variable => variable.StartsWith(prefix, StringComparison.Ordinal));
        return entry is null ? string.Empty : entry[prefix.Length..];
    }

    private static void Set(List<string> environment, string variable)
    {
        if (variable.Length == 0)
        {
            return;
        }

        var name = variable.Split('=')[0];
        var existing = environment.FindIndex(entry => entry.Split('=')[0] == name);
        if (existing >= 0)
        {
            environment[existing] = variable;
        }
        else
        {
            environment.Add(variable);
        }
    }

    private const string DefaultPath = "/usr/local/bin:/usr/bin:/bin:/usr/local/games:/usr/games";

    internal static string VirtualTerminal(string terminal)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(terminal);

        var name = terminal.StartsWith("/dev/", StringComparison.Ordinal) ? terminal["/dev/".Length..] : terminal;
        return name.StartsWith("tty", StringComparison.Ordinal) ? name["tty".Length..] : name;
    }
}
