// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.Core.Branding;

namespace Greetings.Core.Tests.Branding;

public sealed class BrandingLoaderTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "greetings-branding-" + Guid.NewGuid().ToString("N"));

    public BrandingLoaderTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void No_file_yields_the_default_theme()
    {
        var loaded = Loader("absent.json").Load();

        Assert.True(loaded.IsSuccess);
        Assert.Equal(BrandingConfig.Default, loaded.Value);
    }

    [Fact]
    public void A_complete_file_is_applied()
    {
        var loaded = Load(write:
            """
            {
              "title": "Bienvenue",
              "backgroundPath": "/srv/assets/background.png",
              "logoPath": "/srv/assets/logo.png",
              "accentColor": "#112233",
              "textColor": "#FFFFFF"
            }
            """);

        Assert.Equal("Bienvenue", loaded.Title);
        Assert.Equal("/srv/assets/background.png", loaded.BackgroundPath);
        Assert.Equal(BrandingColor.FromRgb(0x11, 0x22, 0x33), loaded.Accent);
        Assert.Equal(BrandingColor.FromRgb(0xFF, 0xFF, 0xFF), loaded.Text);
        Assert.Equal(BrandingConfig.Default.Footer, loaded.Footer);
        Assert.Equal(BrandingConfig.Default.BadgePath, loaded.BadgePath);
    }

    [Fact]
    public void A_partial_file_keeps_the_default_for_the_missing_fields()
    {
        var loaded = Load(write: """{ "title": "Salut" }""");

        Assert.Equal("Salut", loaded.Title);
        Assert.Equal(BrandingConfig.Default.BackgroundPath, loaded.BackgroundPath);
        Assert.Equal(BrandingConfig.Default.Accent, loaded.Accent);
    }

    [Fact]
    public void A_footer_and_badge_are_configurable()
    {
        var loaded = Load(write: """
            {
              "footer": "Workstation Edition - CUSTOM",
              "badgePath": "/srv/assets/badge.png"
            }
            """);

        Assert.Equal("Workstation Edition - CUSTOM", loaded.Footer);
        Assert.Equal("/srv/assets/badge.png", loaded.BadgePath);
    }

    [Fact]
    public void A_broken_file_is_a_named_failure()
    {
        var result = Loader("config.json", write: "{ not json").Load();

        Assert.True(result.TryGetError(out var error));
        Assert.Equal(BrandingErrorCodes.InvalidFile, error.Code);
    }

    [Theory]
    [InlineData("background.png")]
    [InlineData("/srv/assets/../../etc/shadow.png")]
    [InlineData("")]
    public void A_relative_or_traversing_asset_path_falls_back(string path)
    {
        var loaded = Load(write: $$"""{ "backgroundPath": "{{path}}" }""");

        Assert.Equal(BrandingConfig.Default.BackgroundPath, loaded.BackgroundPath);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("two\nlines")]
    public void An_unusable_title_falls_back(string title)
    {
        var loaded = Load(write: $$"""{ "title": {{System.Text.Json.JsonSerializer.Serialize(title)}} }""");

        Assert.Equal(BrandingConfig.Default.Title, loaded.Title);
    }

    [Fact]
    public void An_invalid_colour_falls_back_per_field()
    {
        var loaded = Load(write: """{ "accentColor": "blue", "textColor": "#00FF00" }""");

        Assert.Equal(BrandingConfig.Default.Accent, loaded.Accent);
        Assert.Equal(BrandingColor.FromRgb(0x00, 0xFF, 0x00), loaded.Text);
    }

    [Fact]
    public void An_empty_file_is_a_named_failure()
    {
        var result = Loader("config.json", write: "null").Load();

        Assert.True(result.TryGetError(out var error));
        Assert.Equal(BrandingErrorCodes.InvalidFile, error.Code);
    }

    private BrandingConfig Load(string write) => Loader("config.json", write).Load().ValueOr(BrandingConfig.Default);

    private BrandingLoader Loader(string name, string? write = null)
    {
        var path = Path.Combine(_directory, name);
        if (write is not null)
        {
            File.WriteAllText(path, write);
        }

        return new BrandingLoader(path);
    }
}
