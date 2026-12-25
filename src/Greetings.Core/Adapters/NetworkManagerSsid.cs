// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.ComponentModel;
using System.Diagnostics;

namespace Greetings.Core.Adapters;

internal static class NetworkManagerSsid
{
    private const string Command = "/usr/bin/nmcli";

    private static readonly TimeSpan Budget = TimeSpan.FromMilliseconds(1_000);

    internal static string? Read(string interfaceName)
    {
        if (string.IsNullOrWhiteSpace(interfaceName))
        {
            return null;
        }

        try
        {
            var request = new ProcessStartInfo
            {
                FileName = Command,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            request.ArgumentList.Add("-t");
            request.ArgumentList.Add("-f");
            request.ArgumentList.Add("ACTIVE,SSID");
            request.ArgumentList.Add("dev");
            request.ArgumentList.Add("wifi");
            request.Environment["LC_ALL"] = "C";
            using var process = Process.Start(request);
            if (process is null)
            {
                return null;
            }

            var output = process.StandardOutput.ReadToEnd();
            _ = process.StandardError.ReadToEnd();
            if (!process.WaitForExit((int)Budget.TotalMilliseconds))
            {
                process.Kill(entireProcessTree: true);
                return null;
            }

            return ParseActiveSsid(output);
        }
        catch (Exception exception) when (exception is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    internal static string? ParseActiveSsid(string output)
    {
        ArgumentNullException.ThrowIfNull(output);

        foreach (var line in output.Split('\n'))
        {
            var trimmed = line.TrimEnd('\r');
            if (trimmed.Length == 0)
            {
                continue;
            }

            var separator = trimmed.IndexOf(':');
            if (separator <= 0)
            {
                continue;
            }

            var active = trimmed[..separator];
            if (!string.Equals(active, "yes", StringComparison.Ordinal))
            {
                continue;
            }

            var ssid = Unescape(trimmed[(separator + 1)..]);
            if (ssid.Length > 0)
            {
                return ssid;
            }
        }

        return null;
    }

    private static string Unescape(string value)
    {
        if (!value.Contains('\\', StringComparison.Ordinal))
        {
            return value;
        }

        var builder = new System.Text.StringBuilder(value.Length);
        for (var index = 0; index < value.Length; index++)
        {
            if (value[index] == '\\' && index + 1 < value.Length)
            {
                index += 1;
            }

            builder.Append(value[index]);
        }

        return builder.ToString();
    }
}
