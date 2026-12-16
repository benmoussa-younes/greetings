// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Platform.Linux;
using Core.Results;

namespace Greetings.Core.Adapters;

public sealed record HostKeyboardSettings(string Model, string Layout, string Variant, string Options)
{
    public const string DefaultPath = "/etc/default/keyboard";

    public static HostKeyboardSettings None { get; } = new(string.Empty, string.Empty, string.Empty, string.Empty);

    public static Result<HostKeyboardSettings> Read(string? path = null)
    {
        var file = string.IsNullOrWhiteSpace(path) ? DefaultPath : path;
        var store = new TextFileStore(65_536);
        var read = store.ReadNoFollow(file);
        if (read.TryGetError(out _))
        {
            return Result<HostKeyboardSettings>.Success(None);
        }

        var model = Value(read.Value.Text, "XKBMODEL");
        var layout = Value(read.Value.Text, "XKBLAYOUT");
        var variant = Value(read.Value.Text, "XKBVARIANT");
        var options = Value(read.Value.Text, "XKBOPTIONS");

        return Result<HostKeyboardSettings>.Success(new HostKeyboardSettings(
            IsKeyboardName(model) ? model : string.Empty,
            IsKeyboardName(layout) ? layout : string.Empty,
            variant.Length == 0 || IsKeyboardName(variant) ? variant : string.Empty,
            options.Length == 0 || IsKeyboardName(options) ? options : string.Empty));
    }

    internal static string Value(string text, string key)
    {
        ArgumentNullException.ThrowIfNull(text);

        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (!line.StartsWith(key + "=", StringComparison.Ordinal))
            {
                continue;
            }

            return line[(key.Length + 1)..].Trim().Trim('"').Trim();
        }

        return string.Empty;
    }

    internal static bool IsKeyboardName(string value)
    {
        if (value.Length == 0 || value.Length > 64)
        {
            return false;
        }

        foreach (var character in value)
        {
            var allowed = char.IsAsciiLetterOrDigit(character) || character is '_' or '-' or ',' or '+' or ':';
            if (!allowed)
            {
                return false;
            }
        }

        return true;
    }
}
