// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Greetings.Core.Adapters;

internal static class AccountName
{
    internal const int MaximumLength = 64;

    internal static bool IsSafe(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        if (name.Length == 0 || name.Length > MaximumLength || name == "." || name == "..")
        {
            return false;
        }

        foreach (var character in name)
        {
            var allowed = char.IsAsciiLetterOrDigit(character) || character is '_' or '-' or '.';
            if (!allowed)
            {
                return false;
            }
        }

        return true;
    }
}
