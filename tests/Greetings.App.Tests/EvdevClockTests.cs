// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;
using Greetings.App.Input;

namespace Greetings.App.Tests;

[SupportedOSPlatform("linux")]
public sealed class EvdevClockTests
{
    [Fact]
    public void An_invalid_descriptor_reports_an_error_and_does_not_crash()
    {
        Assert.NotEqual(0, EvdevClock.UseMonotonic(-1));
    }
}
