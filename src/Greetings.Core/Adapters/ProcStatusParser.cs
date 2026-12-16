// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;

namespace Greetings.Core.Adapters;

internal static class ProcStatusParser
{
    private static readonly TimeSpan MaximumUptime = TimeSpan.FromDays(365 * 100);

    internal static TimeSpan? ParseUptime(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var fields = text.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length == 0)
        {
            return null;
        }

        var seconds = ParseDouble(fields[0]);
        if (seconds is null || seconds > MaximumUptime.TotalSeconds)
        {
            return null;
        }

        return TimeSpan.FromSeconds(seconds.Value);
    }

    internal static (double? One, double? Five, double? Fifteen) ParseLoad(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var fields = text.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length < 3)
        {
            return (null, null, null);
        }

        return (ParseDouble(fields[0]), ParseDouble(fields[1]), ParseDouble(fields[2]));
    }

    internal static (long? Total, long? Available) ParseMemory(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        long? total = null;
        long? available = null;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("MemTotal:", StringComparison.Ordinal))
            {
                total = ParseBytes(line);
            }
            else if (line.StartsWith("MemAvailable:", StringComparison.Ordinal))
            {
                available = ParseBytes(line);
            }
        }

        return (total, available);
    }

    private static double? ParseDouble(string value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) &&
        double.IsFinite(parsed) &&
        parsed >= 0
            ? parsed
            : null;

    private static long? ParseBytes(string line)
    {
        var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length < 2 ||
            !long.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var kilobytes) ||
            kilobytes < 0 ||
            kilobytes > long.MaxValue / 1024)
        {
            return null;
        }

        return kilobytes * 1024;
    }
}
