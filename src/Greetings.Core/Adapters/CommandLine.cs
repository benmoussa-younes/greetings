// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Greetings.Core.Adapters;

internal static class CommandLine
{
    internal static IReadOnlyList<string> Split(string line)
    {
        ArgumentNullException.ThrowIfNull(line);

        var tokens = new List<string>();
        var current = new System.Text.StringBuilder();
        var quoted = false;
        var started = false;

        for (var index = 0; index < line.Length; index++)
        {
            var character = line[index];
            if (character == '\\' && index + 1 < line.Length && !quoted)
            {
                current.Append(line[index + 1]);
                index += 1;
                started = true;
                continue;
            }

            if (character == '"')
            {
                quoted = !quoted;
                started = true;
                continue;
            }

            if (!quoted && (character == ' ' || character == '\t'))
            {
                if (started)
                {
                    tokens.Add(current.ToString());
                    current.Clear();
                    started = false;
                }

                continue;
            }

            current.Append(character);
            started = true;
        }

        if (started)
        {
            tokens.Add(current.ToString());
        }

        return tokens;
    }
}
