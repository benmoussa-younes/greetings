// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using System.Text;
using System.Text.Json;
using Core.Platform.Linux;
using Core.Results;

namespace Greetings.Core.Branding;

public sealed class BrandingLoader
{
    public const string DefaultPath = "/etc/bitcrafts/greetings/config.json";

    private const int MaximumTitleLength = 80;

    private const int MaximumFooterLength = 160;

    private readonly string _path;
    private readonly TextFileStore _store = new(65_536);

    public BrandingLoader(string? path = null)
    {
        _path = string.IsNullOrWhiteSpace(path) ? DefaultPath : path;
    }

    public Result<BrandingConfig> Load()
    {
        var read = _store.ReadNoFollow(_path);
        if (read.TryGetError(out _))
        {
            return File.Exists(_path)
                ? Result<BrandingConfig>.Failure(new CoreError(
                    BrandingErrorCodes.Unreadable,
                    "The branding file exists but could not be read as bounded UTF-8."))
                : Result<BrandingConfig>.Success(BrandingConfig.Default);
        }

        BrandingFile? file;
        try
        {
            file = JsonSerializer.Deserialize(read.Value.Text, BrandingJsonContext.Default.BrandingFile);
        }
        catch (JsonException)
        {
            return Result<BrandingConfig>.Failure(new CoreError(
                BrandingErrorCodes.InvalidFile,
                "The branding file is not valid JSON."));
        }

        return file is null
            ? Result<BrandingConfig>.Failure(new CoreError(
                BrandingErrorCodes.InvalidFile,
                "The branding file is empty."))
            : Result<BrandingConfig>.Success(Apply(file));
    }

    internal static BrandingConfig Apply(BrandingFile file)
    {
        ArgumentNullException.ThrowIfNull(file);

        var fallback = BrandingConfig.Default;
        return new BrandingConfig(
            Title(file.Title) ?? fallback.Title,
            AssetPath(file.BackgroundPath) ?? fallback.BackgroundPath,
            AssetPath(file.LogoPath) ?? fallback.LogoPath,
            BrandingColor.TryParse(file.AccentColor, out var accent) ? accent : fallback.Accent,
            BrandingColor.TryParse(file.TextColor, out var text) ? text : fallback.Text,
            Footer(file.Footer) ?? fallback.Footer,
            AssetPath(file.BadgePath) ?? fallback.BadgePath);
    }

    internal static string? Title(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        var trimmed = title.Trim();
        if (trimmed.Length > MaximumTitleLength)
        {
            return null;
        }

        foreach (var rune in trimmed.EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format)
            {
                return null;
            }
        }

        return trimmed;
    }

    internal static string? Footer(string? footer)
    {
        if (string.IsNullOrWhiteSpace(footer))
        {
            return null;
        }

        var trimmed = footer.Trim();
        if (trimmed.Length > MaximumFooterLength)
        {
            return null;
        }

        foreach (var rune in trimmed.EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format)
            {
                return null;
            }
        }

        return trimmed;
    }

    internal static string? AssetPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var trimmed = path.Trim();
        if (!Path.IsPathRooted(trimmed) || trimmed.Contains('\0'))
        {
            return null;
        }

        foreach (var segment in trimmed.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment == "..")
            {
                return null;
            }
        }

        return trimmed;
    }
}
