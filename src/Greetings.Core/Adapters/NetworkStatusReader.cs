// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.Core.Models;

namespace Greetings.Core.Adapters;

public sealed class NetworkStatusReader(string root = "/sys/class/net") : INetworkStatusReader
{
    public NetworkStatus Read()
    {
        try
        {
            if (!Directory.Exists(root))
            {
                return NetworkStatus.None;
            }

            var wired = false;
            foreach (var directory in Directory.GetDirectories(root))
            {
                var name = Path.GetFileName(directory);
                if (name.Length == 0 || name == "lo")
                {
                    continue;
                }

                var state = ReadText(Path.Combine(directory, "operstate"));
                if (!string.Equals(state, "up", StringComparison.Ordinal))
                {
                    continue;
                }

                var carrier = ReadText(Path.Combine(directory, "carrier"));
                if (carrier is not null && carrier != "1")
                {
                    continue;
                }

                if (Directory.Exists(Path.Combine(directory, "wireless")))
                {
                    return new NetworkStatus(NetworkConnectionKind.Wireless);
                }

                wired = true;
            }

            return wired ? new NetworkStatus(NetworkConnectionKind.Wired) : NetworkStatus.None;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return NetworkStatus.None;
        }
    }

    private static string? ReadText(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
