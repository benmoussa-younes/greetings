// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.Core.Branding;

namespace Greetings.Core.Tests.Branding;

public sealed class BrandingColorTests
{
    [Theory]
    [InlineData("#4F8CFF", 0xFF, 0x4F, 0x8C, 0xFF)]
    [InlineData("#ff0000", 0xFF, 0xFF, 0x00, 0x00)]
    [InlineData("#80FF0000", 0x80, 0xFF, 0x00, 0x00)]
    public void A_colour_is_parsed_in_rrggbb_and_aarrggbb(string text, byte alpha, byte red, byte green, byte blue)
    {
        Assert.True(BrandingColor.TryParse(text, out var color));
        Assert.Equal(new BrandingColor(red, green, blue, alpha), color);
    }

    [Theory]
    [InlineData("")]
    [InlineData("4F8CFF")]
    [InlineData("#FFF")]
    [InlineData("#GGGGGG")]
    [InlineData("red")]
    [InlineData(null)]
    public void An_invalid_colour_is_refused(string? text)
    {
        Assert.False(BrandingColor.TryParse(text, out _));
    }

    [Fact]
    public void A_colour_round_trips_through_its_hex_form()
    {
        var color = BrandingColor.FromRgb(0x12, 0x34, 0x56);

        Assert.True(BrandingColor.TryParse(color.ToHex(), out var parsed));
        Assert.Equal(color, parsed);
    }
}
