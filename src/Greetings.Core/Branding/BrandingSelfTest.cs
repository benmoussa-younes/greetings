// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;

namespace Greetings.Core.Branding;

public static class BrandingSelfTest
{
    public static int Run(TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(output);

        var source = new BrandingFile
        {
            Title = "Self test",
            BackgroundPath = "/srv/assets/background.png",
            AccentColor = "#112233",
        };

        BrandingFile? parsed;
        try
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(source, BrandingJsonContext.Default.BrandingFile);
            parsed = JsonSerializer.Deserialize(bytes, BrandingJsonContext.Default.BrandingFile);
        }
        catch (JsonException exception)
        {
            output.WriteLine($"SELF-TEST FAIL: branding JSON: {exception.Message}");
            return 1;
        }

        var config = BrandingLoader.Apply(parsed ?? new BrandingFile());
        if (config.Title != "Self test" ||
            config.BackgroundPath != "/srv/assets/background.png" ||
            config.Accent != BrandingColor.FromRgb(0x11, 0x22, 0x33) ||
            config.Text != BrandingConfig.Default.Text)
        {
            output.WriteLine($"SELF-TEST FAIL: branding mapping produced `{config.Title}`");
            return 1;
        }

        return 0;
    }
}
