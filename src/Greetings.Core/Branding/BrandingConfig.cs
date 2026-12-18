// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Greetings.Core.Branding;

public sealed record BrandingConfig(
    string Title,
    string BackgroundPath,
    string LogoPath,
    BrandingColor Accent,
    BrandingColor Text,
    string Footer = "Workstation Edition - DEBIAN · SYSTEMD · WAYLAND · GNOME",
    string BadgePath = "/usr/share/benmoussa/greetings/workstation-logo.png")
{
    public const string DefaultTitle = "Welcome";

    public const string DefaultFooter = "Workstation Edition - DEBIAN · SYSTEMD · WAYLAND · GNOME";

    public const string DefaultBackgroundPath = "/usr/share/benmoussa/greetings/background.png";

    public const string DefaultLogoPath = "/usr/share/benmoussa/greetings/logo.png";

    public const string DefaultBadgePath = "/usr/share/benmoussa/greetings/workstation-logo.png";

    public static BrandingConfig Default { get; } = new(
        DefaultTitle,
        DefaultBackgroundPath,
        DefaultLogoPath,
        BrandingColor.FromRgb(0x10, 0xB9, 0x81),
        BrandingColor.FromRgb(0xE6, 0xF1, 0xEC),
        DefaultFooter,
        DefaultBadgePath);
}
