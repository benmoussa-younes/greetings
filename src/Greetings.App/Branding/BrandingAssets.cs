// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Core.Platform.Linux;
using Greetings.Core.Branding;

namespace Greetings.App.Branding;

internal sealed record BrandingImage(Bitmap Image, string Source, string? RejectedPath) : IDisposable
{
    public void Dispose() => Image.Dispose();
}

internal static class BrandingAssets
{
    internal const string BackgroundResource = "avares://greetings/Assets/background.png";

    internal const string LogoResource = "avares://greetings/Assets/logo.png";

    internal const string BadgeResource = "avares://greetings/Assets/workstation-logo.png";

    private const long MaximumAssetBytes = 16 * 1024 * 1024;

    internal static BrandingImage LoadBackground(BrandingConfig config) => Load(config.BackgroundPath, BackgroundResource);

    internal static BrandingImage LoadLogo(BrandingConfig config) => Load(config.LogoPath, LogoResource);

    internal static BrandingImage LoadBadge(BrandingConfig config) => Load(config.BadgePath, BadgeResource);

    private static BrandingImage Load(string path, string fallbackUri)
    {
        if (IsRegularBoundedFile(path))
        {
            try
            {
                using var stream = File.OpenRead(path);
                return new BrandingImage(new Bitmap(stream), path, null);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
            }
        }

        using var embedded = AssetLoader.Open(new Uri(fallbackUri));
        return new BrandingImage(new Bitmap(embedded), fallbackUri, path);
    }

    private static bool IsRegularBoundedFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var info = new FileInfo(path);
        if (info.LinkTarget is not null)
        {
            return false;
        }

        if (!LinuxFileSystem.TryStat(path, out var status) || status.Type != LinuxFileType.RegularFile)
        {
            return false;
        }

        return status.Size > 0 && status.Size <= MaximumAssetBytes;
    }
}
