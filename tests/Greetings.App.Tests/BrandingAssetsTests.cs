// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.App.Branding;
using Greetings.Core.Branding;

namespace Greetings.App.Tests;

public sealed class BrandingAssetsTests
{
    [Fact]
    public async Task The_embedded_assets_load_when_the_default_paths_are_absent()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var config = BrandingConfig.Default with
            {
                BackgroundPath = "/srv/absent/background.png",
                LogoPath = "/srv/absent/logo.png",
                BadgePath = "/srv/absent/workstation-logo.png",
            };

            using var background = BrandingAssets.LoadBackground(config);
            using var logo = BrandingAssets.LoadLogo(config);
            using var badge = BrandingAssets.LoadBadge(config);

            Assert.NotNull(background.Image);
            Assert.NotNull(logo.Image);
            Assert.NotNull(badge.Image);
            Assert.Equal(BrandingAssets.BackgroundResource, background.Source);
            Assert.Equal(BrandingAssets.LogoResource, logo.Source);
            Assert.Equal(BrandingAssets.BadgeResource, badge.Source);
        });
    }

    [Fact]
    public async Task A_missing_disk_asset_falls_back_to_the_embedded_one()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var config = BrandingConfig.Default with
            {
                BackgroundPath = "/srv/absent/background.png",
                LogoPath = "/srv/absent/logo.png",
            };

            using var background = BrandingAssets.LoadBackground(config);

            Assert.Equal(BrandingAssets.BackgroundResource, background.Source);
        });
    }

    [Fact]
    public async Task A_disk_logo_is_used_when_it_exists()
    {
        var path = Path.Combine(Path.GetTempPath(), "greetings-logo-" + Guid.NewGuid().ToString("N") + ".png");
        await HeadlessTestSession.RunAsync(() =>
        {
            using var embedded = Avalonia.Platform.AssetLoader.Open(new Uri(BrandingAssets.LogoResource));
            using var file = File.Create(path);
            embedded.CopyTo(file);
        });

        try
        {
            await HeadlessTestSession.RunAsync(() =>
            {
                using var logo = BrandingAssets.LoadLogo(BrandingConfig.Default with { LogoPath = path });

                Assert.Equal(path, logo.Source);
            });
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task A_disk_asset_is_used_when_it_exists()
    {
        var path = Path.Combine(Path.GetTempPath(), "greetings-background-" + Guid.NewGuid().ToString("N") + ".png");
        await HeadlessTestSession.RunAsync(() =>
        {
            using var embedded = Avalonia.Platform.AssetLoader.Open(new Uri(BrandingAssets.BackgroundResource));
            using var file = File.Create(path);
            embedded.CopyTo(file);
        });

        try
        {
            await HeadlessTestSession.RunAsync(() =>
            {
                using var background = BrandingAssets.LoadBackground(BrandingConfig.Default with { BackgroundPath = path });

                Assert.Equal(path, background.Source);
            });
        }
        finally
        {
            File.Delete(path);
        }
    }
}
