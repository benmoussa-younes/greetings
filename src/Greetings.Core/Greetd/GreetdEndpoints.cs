// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Greetings.Core.Greetd;

public static class GreetdEndpoints
{
    public const string SocketVariable = "GREETD_SOCK";

    public const string SocketPath = "/run/greetings/greetd.sock";

    public const string SessionCommand = "cage";

    public const string ProtocolSocketName = "greetd.sock";

    public static string ProtocolSocketFor(string deviceSocketPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceSocketPath);

        return Path.Combine(Path.GetDirectoryName(deviceSocketPath) ?? "/", ProtocolSocketName);
    }

    public static string ResolveSocketPath(Func<string, string?> readVariable)
    {
        ArgumentNullException.ThrowIfNull(readVariable);

        var announced = readVariable(SocketVariable);
        if (announced is not null)
        {
            var candidate = announced.Trim();
            if (candidate.Length > 0 && Path.IsPathRooted(candidate) && !candidate.Contains('\0'))
            {
                return candidate;
            }
        }

        return SocketPath;
    }
}
