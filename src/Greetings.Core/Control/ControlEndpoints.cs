// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Greetings.Core.Control;

public static class ControlEndpoints
{
    public const string SocketVariable = "GREETINGS_CONTROL_SOCK";

    public const string SocketPath = "/run/greetings/control.sock";

    public const string SocketName = "control.sock";

    public static string SocketForDevice(string deviceSocketPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceSocketPath);

        return Path.Combine(Path.GetDirectoryName(deviceSocketPath) ?? "/", SocketName);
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
