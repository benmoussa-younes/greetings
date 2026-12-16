// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;

namespace Greetings.Core.Branding;

public readonly record struct BrandingColor(byte Red, byte Green, byte Blue, byte Alpha)
{
    private const NumberStyles HexDigits = NumberStyles.AllowHexSpecifier;

    public static BrandingColor FromRgb(byte red, byte green, byte blue) => new(red, green, blue, 255);

    public static bool TryParse(string? text, out BrandingColor color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var value = text.Trim();
        if (!value.StartsWith('#'))
        {
            return false;
        }

        var digits = value[1..];
        if (digits.Length == 6)
        {
            return TryParseRgb(digits, 255, out color);
        }

        if (digits.Length != 8)
        {
            return false;
        }

        var alpha = ParseByte(digits[..2]);
        return alpha is not null && TryParseRgb(digits[2..], alpha.Value, out color);
    }

    public string ToHex() => string.Create(
        CultureInfo.InvariantCulture,
        $"#{Alpha:X2}{Red:X2}{Green:X2}{Blue:X2}");

    private static bool TryParseRgb(string rgb, byte alpha, out BrandingColor color)
    {
        color = default;
        if (rgb.Length != 6)
        {
            return false;
        }

        var red = ParseByte(rgb[..2]);
        var green = ParseByte(rgb[2..4]);
        var blue = ParseByte(rgb[4..]);
        if (red is null || green is null || blue is null)
        {
            return false;
        }

        color = new BrandingColor(red.Value, green.Value, blue.Value, alpha);
        return true;
    }

    private static byte? ParseByte(string text) =>
        text.Length == 2 && byte.TryParse(text, HexDigits, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
}
