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
    public string Label => Kind.Length == 0 ? Name : $"{Name} · {Kind}";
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

    public string? StatusLine { get; init; }

    public string? BatteryLine { get; init; }

    public string? Banner { get; init; }

    public string? Confirmation { get; init; }

    public string ConfirmLabel { get; init; } = "Confirm";

    public bool Busy { get; init; }

    public bool HasBanner => Banner is not null;

    public bool HasConfirmation => Confirmation is not null;

    public bool ShowSessionChoice => Sessions.Count > 1;

    public bool HasBattery => !string.IsNullOrEmpty(BatteryLine);

    public CommandSet Commands { get; init; } = CommandSet.Empty;
}
