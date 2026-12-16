// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Media;

namespace Greetings.App.Tests;

public sealed class ProgramTests
{
    [Fact]
    public void The_drm_output_starts_on_the_waves_backdrop_with_partial_presentation()
    {
        var options = Program.OutputOptions();

        Assert.True(options.UsePartialPresentation);
        Assert.Equal(Color.FromRgb(0x04, 0x1F, 0x16), options.InitialBufferSwappingColor);
    }
}
