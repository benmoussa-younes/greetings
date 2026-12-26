// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Greetings.App.Input;
using Greetings.App.Tests.Fixtures;
using Greetings.App.Views;

namespace Greetings.App.Tests;

public sealed class GreeterViewBehaviorTests
{
    [Fact]
    public async Task A_full_status_snapshot_renders_every_glyph_and_readout()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            using var fixture = new GreeterViewFixture();
            var snapshot = GreeterTestSnapshots.Full();

            fixture.Render(snapshot);

            Assert.Equal("Battery 78 % · discharging", fixture.Find<TextBlock>("BatteryText").Text);
            Assert.Equal("Wi-Fi · LabNet", fixture.Find<TextBlock>("NetworkText").Text);
            Assert.Equal("55 %", fixture.Find<TextBlock>("BrightnessValue").Text);
            Assert.Equal("35 %", fixture.Find<TextBlock>("AudioValue").Text);
            Assert.Equal(["NetworkButton", "BrightnessButton", "AudioButton", "BatteryButton", "PowerButton"], fixture.Find<StackPanel>("StatusBar").Children.OfType<Button>().Select(button => button.Name));
            Assert.All(fixture.Find<StackPanel>("StatusBar").Children.OfType<Button>(), button => Assert.True(button.IsEffectivelyVisible));
            Assert.False(fixture.Find<Border>("BatteryReadout").IsVisible);
            Assert.False(fixture.Find<Border>("NetworkReadout").IsVisible);
            Assert.False(fixture.Find<Border>("BrightnessPopover").IsVisible);
            Assert.False(fixture.Find<Border>("AudioPopover").IsVisible);
        });
    }

    [Fact]
    public async Task Popovers_are_mutually_exclusive_toggle_and_reset_with_the_handover()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            using var fixture = new GreeterViewFixture();
            fixture.Render(GreeterTestSnapshots.Full());

            fixture.Click("BrightnessButton");
            Assert.True(fixture.Find<Border>("BrightnessPopover").IsVisible);
            fixture.Click("AudioButton");
            Assert.False(fixture.Find<Border>("BrightnessPopover").IsVisible);
            Assert.True(fixture.Find<Border>("AudioPopover").IsVisible);
            fixture.Click("PowerButton");
            Assert.False(fixture.Find<Border>("AudioPopover").IsVisible);
            Assert.True(fixture.Find<Border>("PowerPopover").IsVisible);
            fixture.Click("PowerButton");
            Assert.False(fixture.Find<Border>("PowerPopover").IsVisible);
            fixture.Click("SessionButton");
            Assert.True(fixture.Find<Border>("SessionPopover").IsVisible);
            fixture.Click("AudioButton");
            Assert.False(fixture.Find<Border>("SessionPopover").IsVisible);

            fixture.View.ResetHandover();
            fixture.Settle();

            Assert.False(fixture.Find<Border>("AudioPopover").IsVisible);
            Assert.False(fixture.Find<Border>("SessionPopover").IsVisible);
            Assert.False(fixture.Find<Border>("PowerPopover").IsVisible);
        });
    }

    [Fact]
    public async Task Escape_closes_a_popover_without_clearing_the_password()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            using var fixture = new GreeterViewFixture();
            fixture.Render(GreeterTestSnapshots.Full());
            fixture.View.Type("secret");

            fixture.Click("BrightnessButton");
            fixture.View.Navigate(GreeterKey.Escape);

            Assert.False(fixture.Find<Border>("BrightnessPopover").IsVisible);
            Assert.Equal("secret", fixture.View.Password);

            fixture.View.Navigate(GreeterKey.Escape);
            Assert.Equal(string.Empty, fixture.View.Password);
        });
    }

    [Fact]
    public async Task Reveal_and_sign_in_controls_close_open_popovers()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            using var fixture = new GreeterViewFixture();
            var commands = new List<string>();
            fixture.View.CommandInvoked += commands.Add;
            fixture.Render(GreeterTestSnapshots.Full());

            fixture.Click("PowerButton");
            fixture.Click("RevealButton");
            Assert.False(fixture.Find<Border>("PowerPopover").IsVisible);
            Assert.Equal('\0', fixture.Find<TextBox>("PasswordBox").PasswordChar);

            fixture.Click("BrightnessButton");
            fixture.Click("SignInButton");
            Assert.False(fixture.Find<Border>("BrightnessPopover").IsVisible);
            Assert.Equal([GreeterCommandIds.Authenticate], commands);
        });
    }

    [Fact]
    public async Task The_power_popover_rows_show_a_glyph_and_text_vertically_centred()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            using var fixture = new GreeterViewFixture();
            fixture.Render(GreeterTestSnapshots.Full());
            fixture.Click("PowerButton");

            Assert.False(fixture.Button("RestartButton").IsFocused);
            Assert.False(fixture.Button("PowerOffButton").IsFocused);
            foreach (var (buttonName, label) in new[] { ("RestartButton", "Restart"), ("PowerOffButton", "Shut down") })
            {
                var button = fixture.Button(buttonName);
                var text = button.GetVisualDescendants().OfType<TextBlock>().Single(block => block.Text == label);
                var glyph = button.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single();
                Assert.True(glyph.Bounds.Width > 0 && glyph.Bounds.Height > 0, $"{buttonName} has no glyph");
                Assert.True(text.Bounds.Width > 0, $"{buttonName} has no text");
                var glyphCenter = glyph.TranslatePoint(new Avalonia.Point(0, glyph.Bounds.Height / 2), button);
                var textCenter = text.TranslatePoint(new Avalonia.Point(0, text.Bounds.Height / 2), button);
                Assert.NotNull(glyphCenter);
                Assert.NotNull(textCenter);
                Assert.Equal(glyphCenter.Value.Y, textCenter.Value.Y, precision: 0);
                Assert.True(glyphCenter.Value.X < textCenter.Value.X, $"{label} text is not right of the glyph");
            }
        });
    }

    [Fact]
    public async Task Hidden_glyphs_are_skipped_by_the_tab_order()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            using var fixture = new GreeterViewFixture();
            var snapshot = GreeterTestSnapshots.Full() with
            {
                Users = [new GreeterUserItem("alice", "Alice")],
                SelectedUser = "alice",
                Sessions = [new GreeterSessionItem("Sway", "Wayland")],
                SelectedSession = "Sway",
                ShowNetwork = false,
                BrightnessPercent = null,
                AudioPercent = null,
                BatteryLine = null,
            };
            fixture.Render(snapshot);
            fixture.View.FocusPassword();

            fixture.View.Navigate(GreeterKey.Tab);
            Assert.True(fixture.Button("PowerButton").IsFocused);
            fixture.View.Navigate(GreeterKey.Tab);
            Assert.True(fixture.Find<TextBox>("PasswordBox").IsFocused);
            Assert.False(fixture.Button("NetworkButton").IsEffectivelyVisible);
            Assert.False(fixture.Button("BrightnessButton").IsEffectivelyVisible);
            Assert.False(fixture.Button("AudioButton").IsEffectivelyVisible);
            Assert.False(fixture.Button("BatteryButton").IsEffectivelyVisible);
        });
    }

    [Fact]
    public async Task Busy_disables_the_status_controls_and_closes_a_popover()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            using var fixture = new GreeterViewFixture();
            fixture.Render(GreeterTestSnapshots.Full());
            fixture.Click("BrightnessButton");
            Assert.True(fixture.Find<Border>("BrightnessPopover").IsVisible);

            fixture.Render(GreeterTestSnapshots.Full() with { Busy = true });

            Assert.False(fixture.Find<Border>("BrightnessPopover").IsVisible);
            foreach (var name in new[] { "NetworkButton", "BrightnessButton", "AudioButton", "BatteryButton", "PowerButton" })
            {
                Assert.False(fixture.Button(name).IsEnabled);
            }

            Assert.False(fixture.Find<Slider>("BrightnessSlider").IsEnabled);
            Assert.False(fixture.Find<Slider>("AudioSlider").IsEnabled);
        });
    }

    [Fact]
    public async Task Slider_and_keyboard_changes_publish_and_labels_follow_the_snapshot()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            using var fixture = new GreeterViewFixture();
            var audio = new List<int>();
            fixture.View.AudioChanged += audio.Add;
            fixture.Render(GreeterTestSnapshots.Full());
            fixture.Click("AudioButton");
            var slider = fixture.Find<Slider>("AudioSlider");
            Assert.Equal(35, slider.Value);

            slider.Value = 70;
            Assert.Equal([70], audio);
            fixture.Render(GreeterTestSnapshots.Full() with { AudioPercent = 70 });
            Assert.Equal("70 %", fixture.Find<TextBlock>("AudioValue").Text);
            Assert.Equal(70, slider.Value);

            fixture.View.Navigate(GreeterKey.Left);
            Assert.Equal([70, 65], audio);
            fixture.Render(GreeterTestSnapshots.Full() with { AudioPercent = 65 });
            fixture.View.Navigate(GreeterKey.Right);
            Assert.Equal([70, 65, 70], audio);
        });
    }

    [Fact]
    public async Task Rendering_a_snapshot_never_publishes_slider_changes()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            using var fixture = new GreeterViewFixture();
            var brightness = new List<int>();
            var audio = new List<int>();
            fixture.View.BrightnessChanged += brightness.Add;
            fixture.View.AudioChanged += audio.Add;

            fixture.Render(GreeterTestSnapshots.Full());
            fixture.Render(GreeterTestSnapshots.Full() with { BrightnessPercent = 15, AudioPercent = 95 });

            Assert.Empty(brightness);
            Assert.Empty(audio);
            Assert.Equal(15, fixture.Find<Slider>("BrightnessSlider").Value);
            Assert.Equal(95, fixture.Find<Slider>("AudioSlider").Value);
        });
    }

    [Fact]
    public async Task Brightness_and_audio_hover_readouts_show_the_current_values()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            using var fixture = new GreeterViewFixture();
            fixture.Render(GreeterTestSnapshots.Full());

            fixture.View.SetHover("BrightnessButton");
            fixture.Settle();
            Assert.True(fixture.Find<Border>("BrightnessReadout").IsVisible);
            Assert.Equal("Brightness 55 %", fixture.Find<TextBlock>("BrightnessText").Text);
            Assert.False(fixture.Find<Border>("AudioReadout").IsVisible);

            fixture.View.SetHover("AudioButton");
            fixture.Settle();
            Assert.False(fixture.Find<Border>("BrightnessReadout").IsVisible);
            Assert.True(fixture.Find<Border>("AudioReadout").IsVisible);
            Assert.Equal("Audio 35 %", fixture.Find<TextBlock>("AudioText").Text);

            fixture.Render(GreeterTestSnapshots.Full() with { BrightnessPercent = null, AudioPercent = null });
            fixture.View.SetHover("BrightnessButton");
            fixture.Settle();
            Assert.False(fixture.Find<Border>("BrightnessReadout").IsVisible);
            Assert.False(fixture.Find<Border>("AudioReadout").IsVisible);
        });
    }

    [Fact]
    public async Task Keyboard_steps_clamp_at_zero_and_one_hundred()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            using var fixture = new GreeterViewFixture();
            var brightness = new List<int>();
            fixture.View.BrightnessChanged += brightness.Add;
            fixture.Render(GreeterTestSnapshots.Full() with { BrightnessPercent = 100 });
            fixture.Click("BrightnessButton");
            fixture.View.Navigate(GreeterKey.Right);
            Assert.Empty(brightness);

            fixture.Render(GreeterTestSnapshots.Full() with { BrightnessPercent = 5 });
            fixture.View.Navigate(GreeterKey.Left);
            Assert.Empty(brightness);

            fixture.Render(GreeterTestSnapshots.Full() with { BrightnessPercent = 50 });
            fixture.View.Navigate(GreeterKey.Right);
            Assert.Equal([55], brightness);
        });
    }

    [Fact]
    public async Task The_brightness_slider_handler_never_publishes_below_five()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            using var fixture = new GreeterViewFixture();
            var brightness = new List<int>();
            fixture.View.BrightnessChanged += brightness.Add;
            fixture.Render(GreeterTestSnapshots.Full() with { BrightnessPercent = 50 });
            fixture.Click("BrightnessButton");

            var slider = fixture.Find<Slider>("BrightnessSlider");
            slider.Minimum = 0;
            slider.Value = 0;

            Assert.Equal([5], brightness);
        });
    }

    [Fact]
    public async Task Open_popovers_stay_open_and_refresh_when_values_change()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            using var fixture = new GreeterViewFixture();
            fixture.Render(GreeterTestSnapshots.Full());
            fixture.Click("BrightnessButton");

            fixture.Render(GreeterTestSnapshots.Full() with { BrightnessPercent = 80 });

            Assert.True(fixture.Find<Border>("BrightnessPopover").IsVisible);
            Assert.Equal("80 %", fixture.Find<TextBlock>("BrightnessValue").Text);
            Assert.Equal(80, fixture.Find<Slider>("BrightnessSlider").Value);
        });
    }

    [Fact]
    public async Task A_busy_greeter_closes_open_popovers()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            using var fixture = new GreeterViewFixture();
            fixture.Render(GreeterTestSnapshots.Full());
            fixture.Click("BrightnessButton");

            fixture.Render(GreeterTestSnapshots.Full() with { Busy = true });

            Assert.False(fixture.Find<Border>("BrightnessPopover").IsVisible);
        });
    }

    [Fact]
    public async Task A_disappearing_battery_hides_its_readout()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            using var fixture = new GreeterViewFixture();
            fixture.Render(GreeterTestSnapshots.Full());
            fixture.View.SetHover("BatteryButton");
            fixture.Settle();
            Assert.True(fixture.Find<Border>("BatteryReadout").IsVisible);

            fixture.Render(GreeterTestSnapshots.Full() with { BatteryLine = null });

            Assert.False(fixture.Find<Border>("BatteryReadout").IsVisible);
            Assert.False(fixture.Button("BatteryButton").IsEffectivelyVisible);
            fixture.View.SetHover("BatteryButton");
            fixture.Settle();
            Assert.False(fixture.Find<Border>("BatteryReadout").IsVisible);
        });
    }

    [Fact]
    public async Task Missing_selections_fall_back_to_the_first_account_and_session()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            using var fixture = new GreeterViewFixture();
            fixture.Render(GreeterTestSnapshots.Full() with { SelectedUser = "ghost", SelectedSession = "ghost" });

            Assert.Equal("Alice", fixture.Find<TextBlock>("SelectedUserName").Text);
            Assert.Equal("alice", fixture.Find<TextBlock>("SelectedUserAccount").Text);
            Assert.Equal("Sway · Wayland", fixture.View.DataContext is GreeterSnapshot snapshot ? snapshot.SelectedSessionLabel : string.Empty);
            Assert.Equal(0, fixture.Find<ListBox>("UserList").SelectedIndex);
            Assert.Equal(0, fixture.Find<ListBox>("SessionList").SelectedIndex);
        });
    }

    [Fact]
    public void Snapshot_helpers_handle_empty_and_boundary_values()
    {
        var empty = GreeterSnapshot.Empty;
        Assert.False(empty.ShowBrightness);
        Assert.False(empty.ShowAudio);
        Assert.False(empty.ShowNetwork);
        Assert.Equal("?", empty.SelectedUserInitial);
        Assert.Equal(string.Empty, empty.SelectedSessionLabel);
        Assert.Equal(0, empty.BrightnessSliderValue);

        var boundary = new GreeterSnapshot { BrightnessPercent = 0, AudioPercent = 100 };
        Assert.Equal("0 %", boundary.BrightnessValue);
        Assert.Equal("100 %", boundary.AudioValue);
        Assert.Equal(0, boundary.BrightnessSliderValue);
        Assert.Equal(100, boundary.AudioSliderValue);
    }
}
