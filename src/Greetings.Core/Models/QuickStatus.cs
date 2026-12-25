// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Greetings.Core.Models;

public sealed record QuickStatus(int? BrightnessPercent, int? AudioPercent)
{
    public const int MinimumBrightnessPercent = 5;

    public static QuickStatus Unavailable { get; } = new(null, null);

    public bool HasBrightness => BrightnessPercent is not null;

    public bool HasAudio => AudioPercent is not null;
}
