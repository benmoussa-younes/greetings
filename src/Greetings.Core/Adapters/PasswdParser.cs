// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using Greetings.Core.Models;

namespace Greetings.Core.Adapters;

internal static class PasswdParser
{
    private const uint MinimumInteractiveUid = 1000;
    private const uint MaximumInteractiveUid = 60000;

    internal static IReadOnlyList<GreeterUser> Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var users = new List<GreeterUser>();
        foreach (var line in text.Split('\n'))
        {
            var user = ParseLine(line);
            if (user is not null)
            {
                users.Add(user);
            }
        }

        return users;
    }

    internal static GreeterUser? ParseLine(string line)
    {
        ArgumentNullException.ThrowIfNull(line);

        var fields = line.TrimEnd('\r').Split(':');
        if (fields.Length != 7)
        {
            return null;
        }

        var name = fields[0];
        if (!AccountName.IsSafe(name))
        {
            return null;
        }

        if (!uint.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out var uid))
        {
            return null;
        }

        if (uid < MinimumInteractiveUid || uid >= MaximumInteractiveUid)
        {
            return null;
        }

        var displayName = fields[4].Split(',')[0].Trim();
        return IsInteractiveShell(fields[6])
            ? new GreeterUser(name, uid, displayName.Length == 0 ? name : displayName)
            : null;
    }

    private static bool IsInteractiveShell(string shell) =>
        shell.Length > 0 &&
        !shell.EndsWith("nologin", StringComparison.Ordinal) &&
        !shell.EndsWith("/false", StringComparison.Ordinal) &&
        !shell.EndsWith("/sync", StringComparison.Ordinal);
}
