// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Controls;
using Avalonia.Media;
using Greetings.App.Views;

namespace Greetings.App.Tests;

public sealed class GreeterWindowTests
{
    [Fact]
    public async Task The_window_is_a_borderless_fullscreen_greeter()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var window = new GreeterWindow(new CompositionRoot(), report: null);
            try
            {
                Assert.Equal(WindowState.Normal, window.WindowState);
                Assert.Equal(WindowDecorations.None, window.WindowDecorations);
                Assert.False(window.ExtendClientAreaToDecorationsHint);
                Assert.False(window.CanResize);
                Assert.False(window.ShowInTaskbar);
                Assert.IsType<GreeterView>(window.Content);
                Assert.NotNull(window.Background);
                Assert.IsType<ImageBrush>(window.Background);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_window_hosts_a_presenter_that_is_not_started_before_it_opens()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var window = new GreeterWindow(new CompositionRoot(), report: null);
            try
            {
                Assert.False(window.Greeter.IsInitialized);
                Assert.False(window.Greeter.IsActive);
            }
            finally
            {
                window.Close();
            }
        });
    }
}
