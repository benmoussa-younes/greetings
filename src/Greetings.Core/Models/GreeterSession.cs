// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Greetings.Core.Models;

public enum GreeterSessionKind
{
    Wayland,

    X11,
}

public sealed record GreeterSession(
    string Name,
    IReadOnlyList<string> Command,
    GreeterSessionKind Kind,
    string Source,
    string DesktopNames);
