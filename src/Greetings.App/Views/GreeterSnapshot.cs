// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using Core.Mvp.Presentation;

namespace Greetings.App.Views;

public sealed record GreeterUserItem(string Name, string DisplayName)
{
    public string Initial
    {
        get
        {
            var source = (string.IsNullOrWhiteSpace(DisplayName) ? Name : DisplayName).Trim();
            return source.Length == 0 ? "?" : StringInfo.GetNextTextElement(source).ToUpperInvariant();
        }
    }
}

public sealed record GreeterSessionItem(string Name, string Kind)
{
    public string Label
    {
        get
        {
            if (Kind.Length == 0
                || Name.Contains(Kind, StringComparison.OrdinalIgnoreCase)
                || (Kind == "X11" && Name.Contains("Xorg", StringComparison.OrdinalIgnoreCase)))
            {
                return Name;
            }

            return $"{Name} · {Kind}";
        }
    }
}

public sealed record GreeterSnapshot
{
    public static GreeterSnapshot Empty { get; } = new();

    public string Title { get; init; } = "Welcome";

    public string Clock { get; init; } = string.Empty;

    public string Date { get; init; } = string.Empty;

    public IReadOnlyList<GreeterUserItem> Users { get; init; } = [];

    public string? SelectedUser { get; init; }

    public IReadOnlyList<GreeterSessionItem> Sessions { get; init; } = [];

    public string? SelectedSession { get; init; }

    public string? BatteryLine { get; init; }

    public bool ShowNetwork { get; init; }

    public bool NetworkIsWireless { get; init; }

    public string? NetworkLine { get; init; }

    public int? BrightnessPercent { get; init; }

    public int? AudioPercent { get; init; }

    public string? Banner { get; init; }

    public string? Confirmation { get; init; }

    public string ConfirmLabel { get; init; } = "Confirm";

    public bool Busy { get; init; }

    public bool HasBanner => Banner is not null;

    public bool HasConfirmation => Confirmation is not null;

    public bool ShowSessionChoice => Sessions.Count > 1;

    public bool ShowUserRail => Users.Count > 1;

    public GreeterUserItem? SelectedUserItem
    {
        get
        {
            for (var index = 0; index < Users.Count; index++)
            {
                if (Users[index].Name == SelectedUser)
                {
                    return Users[index];
                }
            }

            return Users.Count > 0 ? Users[0] : null;
        }
    }

    public string SelectedUserInitial => SelectedUserItem?.Initial ?? "?";

    public string SelectedUserDisplayName => SelectedUserItem?.DisplayName ?? string.Empty;

    public string SelectedUserAccount => SelectedUserItem?.Name ?? string.Empty;

    public GreeterSessionItem? SelectedSessionItem
    {
        get
        {
            for (var index = 0; index < Sessions.Count; index++)
            {
                if (Sessions[index].Name == SelectedSession)
                {
                    return Sessions[index];
                }
            }

            return Sessions.Count > 0 ? Sessions[0] : null;
        }
    }

    public string SelectedSessionLabel => SelectedSessionItem?.Label ?? string.Empty;

    public bool HasBattery => !string.IsNullOrEmpty(BatteryLine);

    public bool ShowBrightness => BrightnessPercent is not null;

    public bool ShowAudio => AudioPercent is not null;

    public double BrightnessSliderValue => BrightnessPercent ?? 0;

    public double AudioSliderValue => AudioPercent ?? 0;

    public string BrightnessValue => BrightnessPercent is null ? string.Empty : $"{BrightnessPercent.Value} %";

    public string AudioValue => AudioPercent is null ? string.Empty : $"{AudioPercent.Value} %";

    public string? BrightnessLine => BrightnessPercent is null ? null : $"Brightness {BrightnessPercent.Value} %";

    public string? AudioLine => AudioPercent is null ? null : $"Audio {AudioPercent.Value} %";

    public CommandSet Commands { get; init; } = CommandSet.Empty;
}
