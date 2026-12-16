// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;

namespace Greetings.Core.Adapters;

internal sealed record DesktopEntry(string Name, IReadOnlyList<string> Command, string DesktopNames);

internal static class DesktopEntryParser
{
    private const string Section = "[Desktop Entry]";

    internal static Result<DesktopEntry?> Read(string text, string source)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(source);

        var inSection = false;
        var name = string.Empty;
        var command = string.Empty;
        var type = string.Empty;
        var desktopNames = string.Empty;
        var hidden = false;
        var noDisplay = false;

        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith(';'))
            {
                continue;
            }

            if (line.StartsWith('['))
            {
                inSection = string.Equals(line.Trim(), Section, StringComparison.Ordinal);
                continue;
            }

            if (!inSection)
            {
                continue;
            }

            var separator = line.IndexOf('=', StringComparison.Ordinal);
            if (separator <= 0)
            {
                continue;
            }

            var key = line[..separator].Trim();
            var value = line[(separator + 1)..].Trim();
            switch (key)
            {
                case "Name":
                    name = value;
                    break;
                case "Exec":
                    command = value;
                    break;
                case "Type":
                    type = value;
                    break;
                case "DesktopNames":
                    desktopNames = value;
                    break;
                case "Hidden":
                    hidden = IsTrue(value);
                    break;
                case "NoDisplay":
                    noDisplay = IsTrue(value);
                    break;
                default:
                    break;
            }
        }

        if (hidden || noDisplay)
        {
            return Result<DesktopEntry?>.Success(null);
        }

        if (type.Length > 0 && type != "Application")
        {
            return Result<DesktopEntry?>.Success(null);
        }

        if (name.Length == 0 || command.Length == 0)
        {
            return Result<DesktopEntry?>.Failure(new CoreError(
                SessionErrorCodes.Malformed,
                $"The session file {source} carries no Name or no Exec."));
        }

        var argv = StripFieldCodes(CommandLine.Split(command));
        if (argv.Count == 0)
        {
            return Result<DesktopEntry?>.Failure(new CoreError(
                SessionErrorCodes.Malformed,
                $"The session file {source} carries an empty command."));
        }

        return Result<DesktopEntry?>.Success(new DesktopEntry(name, argv, desktopNames));
    }

    private static bool IsTrue(string value) =>
        string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);

    private static List<string> StripFieldCodes(IReadOnlyList<string> argv)
    {
        var cleaned = new List<string>(argv.Count);
        foreach (var argument in argv)
        {
            if (TryStripFieldCodes(argument, out var stripped))
            {
                cleaned.Add(stripped);
            }
        }

        return cleaned;
    }

    private static bool TryStripFieldCodes(string argument, out string stripped)
    {
        var builder = new System.Text.StringBuilder(argument.Length);
        for (var index = 0; index < argument.Length; index++)
        {
            if (argument[index] != '%')
            {
                builder.Append(argument[index]);
                continue;
            }

            if (index + 1 < argument.Length && argument[index + 1] == '%')
            {
                builder.Append('%');
                index += 1;
                continue;
            }

            stripped = argument;
            return false;
        }

        stripped = builder.ToString();
        return true;
    }
}
