// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal static class LogindSessionState
{
    private const string Root = "/run/systemd/sessions";

    internal static (string Id, string User)? TryFindSession(int terminal) => TryFindSession(Root, terminal);

    internal static (string Id, string User)? TryFindSession(string directory, int terminal)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        try
        {
            if (!Directory.Exists(directory))
            {
                return null;
            }

            foreach (var path in Directory.GetFiles(directory))
            {
                if (path.EndsWith(".json", StringComparison.Ordinal) || path.EndsWith(".ref", StringComparison.Ordinal))
                {
                    continue;
                }

                if (Read(path, terminal) is { } user)
                {
                    return (Path.GetFileName(path), user);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        return null;
    }

    private static string? Read(string path, int terminal)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in File.ReadLines(path))
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            var separator = line.IndexOf('=', StringComparison.Ordinal);
            if (separator > 0)
            {
                values[line[..separator]] = line[(separator + 1)..];
            }
        }

        var active = values.TryGetValue("ACTIVE", out var activeValue) && activeValue == "1";
        var state = values.TryGetValue("STATE", out var stateValue) && stateValue == "active";
        var userSession = values.TryGetValue("CLASS", out var classValue) && classValue == "user";
        var sameTerminal = values.TryGetValue("VTNR", out var terminalValue) && terminalValue == terminal.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var user = values.TryGetValue("USER", out var userValue) ? userValue : string.Empty;
        return active && state && userSession && sameTerminal && user.Length > 0 ? user : null;
    }
}
