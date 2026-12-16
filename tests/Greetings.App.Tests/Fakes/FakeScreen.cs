// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.LinuxFramebuffer.Input;

namespace Greetings.App.Tests;

internal sealed class FakeScreen : IScreenInfoProvider
{
    public Size ScaledSize => new(1920, 1080);
}
