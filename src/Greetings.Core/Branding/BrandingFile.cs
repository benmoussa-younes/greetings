// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json.Serialization;

namespace Greetings.Core.Branding;

internal sealed record BrandingFile
{
    [JsonPropertyName("title")]
    public string? Title { get; init; }

    [JsonPropertyName("backgroundPath")]
    public string? BackgroundPath { get; init; }

    [JsonPropertyName("logoPath")]
    public string? LogoPath { get; init; }

    [JsonPropertyName("accentColor")]
    public string? AccentColor { get; init; }

    [JsonPropertyName("textColor")]
    public string? TextColor { get; init; }

    [JsonPropertyName("footer")]
    public string? Footer { get; init; }

    [JsonPropertyName("badgePath")]
    public string? BadgePath { get; init; }
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(BrandingFile))]
internal sealed partial class BrandingJsonContext : JsonSerializerContext
{
}
