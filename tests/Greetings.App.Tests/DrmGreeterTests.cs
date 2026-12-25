// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Greetings.App.Input;
using Greetings.App.Views;

namespace Greetings.App.Tests;

public sealed class DrmGreeterTests
{
    [Fact]
    public void The_drm_flag_selects_the_default_card()
    {
        Assert.True(Program.TryReadDrm(["--drm"], out var card, out var events));
        Assert.Equal("/dev/dri/card0", card);
        Assert.Empty(events);
    }

    [Fact]
    public void The_drm_and_events_values_are_read()
    {
        Assert.True(Program.TryReadDrm(["--drm", "/dev/dri/card1", "--events", "/dev/input/event0,/dev/input/event3"], out var card, out var events));
        Assert.Equal("/dev/dri/card1", card);
        Assert.Equal(["/dev/input/event0", "/dev/input/event3"], events);
    }

    [Fact]
    public void Without_the_flag_the_wayland_path_stays()
    {
        Assert.False(Program.TryReadDrm(["--self-test"], out _, out _));
    }

    [Fact]
    public async Task Hovering_the_power_buttons_publishes_the_hover_class()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var greeter = new DrmGreeter(new CompositionRoot(), report: null);
            var window = new Window { Content = greeter.Root, Width = 1280, Height = 800 };
            window.Show();
            try
            {
                Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                window.Measure(new Size(1280, 800));
                window.Arrange(new Rect(0, 0, 1280, 800));
                window.UpdateLayout();
                Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                Assert.True(greeter.Root.Bounds.Width > 0, "the greeter root has no layout");

                var power = greeter.View.PowerButton;
                Assert.True(power.Bounds.Width > 0, "the power button has no layout");
                var powerCenter = power.TranslatePoint(new Point(power.Bounds.Width / 2, power.Bounds.Height / 2), greeter.Root);
                Assert.NotNull(powerCenter);
                greeter.MoveCursor(powerCenter.Value - greeter.Cursor);
                Assert.Contains("hover", power.Classes);
                greeter.PointerDown();
                greeter.PointerUp();
                Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                window.Measure(new Size(1280, 800));
                window.Arrange(new Rect(0, 0, 1280, 800));
                window.UpdateLayout();
                Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                Assert.True(greeter.View.FindControl<Border>("PowerPopover")!.IsVisible);

                foreach (var button in new[] { greeter.View.RestartButton, greeter.View.PowerOffButton })
                {
                    Assert.True(button.Bounds.Width > 0, "the power action has no layout");
                    var center = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), greeter.Root);
                    Assert.NotNull(center);
                    greeter.MoveCursor(center.Value - greeter.Cursor);
                    Assert.Contains("hover", button.Classes);
                }

                greeter.MoveCursor(new Point(2, 2) - greeter.Cursor);
                Assert.DoesNotContain("hover", greeter.View.RestartButton.Classes);
                Assert.DoesNotContain("hover", greeter.View.PowerOffButton.Classes);
            }
            finally
            {
                window.Close();
                greeter.Dispose();
            }
        });
    }

    [Fact]
    public async Task A_click_with_the_cursor_over_sign_in_invokes_the_authenticate_command()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var greeter = new DrmGreeter(new CompositionRoot(), report: null);
            var window = new Window { Content = greeter.Root, Width = 1280, Height = 800 };
            window.Show();
            try
            {
                var commands = new List<string>();
                greeter.View.CommandInvoked += commands.Add;
                Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                window.Measure(new Size(1280, 800));
                window.Arrange(new Rect(0, 0, 1280, 800));
                window.UpdateLayout();
                Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                var button = greeter.View.SignInButton;
                Assert.True(button.Bounds.Width > 0, "the sign-in button has no layout");
                var center = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), greeter.Root);
                Assert.NotNull(center);

                greeter.MoveCursor(center.Value - greeter.Cursor);
                var hit = greeter.View.InputHitTest(greeter.Cursor) as Control;
                Assert.NotNull(hit as Button ?? hit?.FindAncestorOfType<Button>());
                greeter.Click();

                Assert.Equal([GreeterCommandIds.Authenticate], commands);
            }
            finally
            {
                window.Close();
                greeter.Dispose();
            }
        });
    }

    [Fact]
    public async Task A_click_on_the_password_field_closes_the_power_popover()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var greeter = new DrmGreeter(new CompositionRoot(), report: null);
            var window = new Window { Content = greeter.Root, Width = 1280, Height = 800 };
            window.Show();
            try
            {
                greeter.View.Render(new GreeterSnapshot
                {
                    Users = [new GreeterUserItem("alice", "Alice")],
                    SelectedUser = "alice",
                    Sessions = [new GreeterSessionItem("Sway", "Wayland")],
                    SelectedSession = "Sway",
                });
                Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                window.Measure(new Size(1280, 800));
                window.Arrange(new Rect(0, 0, 1280, 800));
                window.UpdateLayout();
                Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();

                var power = greeter.View.FindControl<Button>("PowerButton")!;
                var powerCenter = power.TranslatePoint(new Point(power.Bounds.Width / 2, power.Bounds.Height / 2), greeter.Root);
                Assert.NotNull(powerCenter);
                greeter.MoveCursor(powerCenter.Value - greeter.Cursor);
                greeter.Click();
                Assert.True(greeter.View.FindControl<Border>("PowerPopover")!.IsVisible);

                var password = greeter.View.FindControl<TextBox>("PasswordBox")!;
                var passwordCenter = password.TranslatePoint(new Point(password.Bounds.Width / 2, password.Bounds.Height / 2), greeter.Root);
                Assert.NotNull(passwordCenter);
                greeter.MoveCursor(passwordCenter.Value - greeter.Cursor);
                greeter.Click();

                Assert.False(greeter.View.FindControl<Border>("PowerPopover")!.IsVisible);
                Assert.True(password.IsFocused);

                greeter.View.FocusPassword();
                greeter.View.Navigate(GreeterKey.Tab);
                Assert.True(power.IsFocused);

                greeter.MoveCursor(passwordCenter.Value - greeter.Cursor);
                greeter.Click();

                Assert.True(password.IsFocused);
                Assert.False(power.IsFocused);
                var submitted = 0;
                greeter.View.PasswordSubmitted += () => submitted += 1;
                greeter.View.Type("secret");
                greeter.View.Submit();
                Assert.Equal(1, submitted);
                Assert.False(greeter.View.FindControl<Border>("PowerPopover")!.IsVisible);
            }
            finally
            {
                window.Close();
                greeter.Dispose();
            }
        });
    }

    [Fact]
    public async Task A_click_on_the_brightness_slider_sets_the_level_and_battery_hover_shows_the_readout()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var greeter = new DrmGreeter(new CompositionRoot(), report: null);
            var window = new Window { Content = greeter.Root, Width = 1280, Height = 800 };
            window.Show();
            try
            {
                var brightness = new List<int>();
                greeter.View.BrightnessChanged += brightness.Add;
                greeter.View.Render(new GreeterSnapshot
                {
                    Users = [new GreeterUserItem("alice", "Alice")],
                    SelectedUser = "alice",
                    Sessions = [new GreeterSessionItem("Sway", "Wayland")],
                    SelectedSession = "Sway",
                    BatteryLine = "Battery 80 % · charging",
                    BrightnessPercent = 50,
                    AudioPercent = 40,
                });
                Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                window.Measure(new Size(1280, 800));
                window.Arrange(new Rect(0, 0, 1280, 800));
                window.UpdateLayout();
                Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();

                var battery = greeter.View.FindControl<Button>("BatteryButton")!;
                var batteryCenter = battery.TranslatePoint(new Point(battery.Bounds.Width / 2, battery.Bounds.Height / 2), greeter.Root);
                Assert.NotNull(batteryCenter);
                greeter.MoveCursor(batteryCenter.Value - greeter.Cursor);
                Assert.True(greeter.View.FindControl<Border>("BatteryReadout")!.IsVisible);
                greeter.MoveCursor(new Point(2, 2) - greeter.Cursor);
                Assert.False(greeter.View.FindControl<Border>("BatteryReadout")!.IsVisible);

                var brightnessButton = greeter.View.FindControl<Button>("BrightnessButton")!;
                var buttonCenter = brightnessButton.TranslatePoint(new Point(brightnessButton.Bounds.Width / 2, brightnessButton.Bounds.Height / 2), greeter.Root);
                Assert.NotNull(buttonCenter);
                greeter.MoveCursor(buttonCenter.Value - greeter.Cursor);
                greeter.Click();
                Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                window.Measure(new Size(1280, 800));
                window.Arrange(new Rect(0, 0, 1280, 800));
                window.UpdateLayout();
                Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();

                Assert.True(greeter.View.FindControl<Border>("BrightnessPopover")!.IsVisible);
                var slider = greeter.View.FindControl<Slider>("BrightnessSlider")!;
                Assert.True(slider.Bounds.Width > 0, "the brightness slider has no layout");
                var point = slider.TranslatePoint(new Point(slider.Bounds.Width * 0.25, slider.Bounds.Height / 2), greeter.Root);
                Assert.NotNull(point);
                greeter.MoveCursor(point.Value - greeter.Cursor);
                greeter.Click();

                var applied = Assert.Single(brightness);
                Assert.InRange(applied, 23, 27);

                brightness.Clear();
                Point SliderPoint(double fraction)
                {
                    var value = slider.TranslatePoint(new Point(slider.Bounds.Width * fraction, slider.Bounds.Height / 2), greeter.Root);
                    Assert.NotNull(value);
                    return value.Value;
                }

                greeter.MoveCursor(SliderPoint(0.20) - greeter.Cursor);
                greeter.PointerDown();
                Assert.Single(brightness);
                greeter.MoveCursor(SliderPoint(0.40) - greeter.Cursor);
                greeter.MoveCursor(SliderPoint(0.60) - greeter.Cursor);
                greeter.MoveCursor(SliderPoint(0.80) - greeter.Cursor);
                greeter.PointerUp();
                Assert.True(brightness.Count >= 3, $"the drag emitted {brightness.Count} levels");
                Assert.InRange(brightness[^1], 78, 82);
                var last = brightness[^1];
                greeter.MoveCursor(SliderPoint(0.95) - greeter.Cursor);
                Assert.Equal(last, brightness[^1]);
            }
            finally
            {
                window.Close();
                greeter.Dispose();
            }
        });
    }

    [Fact]
    public async Task A_click_with_the_cursor_over_another_account_selects_it()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var greeter = new DrmGreeter(new CompositionRoot(), report: null);
            var window = new Window { Content = greeter.Root, Width = 1280, Height = 800 };
            window.Show();
            try
            {
                var selected = new List<string>();
                greeter.View.UserSelected += selected.Add;
                greeter.View.Render(new GreeterSnapshot
                {
                    Users =
                    [
                        new GreeterUserItem("alice", "Alice"),
                        new GreeterUserItem("bob", "Bob"),
                    ],
                    SelectedUser = "alice",
                });
                Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                window.Measure(new Size(1280, 800));
                window.Arrange(new Rect(0, 0, 1280, 800));
                window.UpdateLayout();
                Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                var list = greeter.View.FindControl<ListBox>("UserList")!;
                var item = list.GetVisualDescendants().OfType<ListBoxItem>().ElementAt(1);
                Assert.True(item.Bounds.Width > 0, "the account row has no layout");
                var center = item.TranslatePoint(new Point(item.Bounds.Width / 2, item.Bounds.Height / 2), greeter.Root);
                Assert.NotNull(center);

                greeter.MoveCursor(center.Value - greeter.Cursor);
                greeter.Click();

                Assert.Equal(["bob"], selected);
                Assert.Equal(1, list.SelectedIndex);
            }
            finally
            {
                window.Close();
                greeter.Dispose();
            }
        });
    }

    [Fact]
    public async Task A_click_with_the_cursor_over_another_session_selects_it()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var greeter = new DrmGreeter(new CompositionRoot(), report: null);
            var window = new Window { Content = greeter.Root, Width = 1280, Height = 800 };
            window.Show();
            try
            {
                var selected = new List<string>();
                greeter.View.SessionSelected += selected.Add;
                greeter.View.Render(new GreeterSnapshot
                {
                    Users = [new GreeterUserItem("alice", "Alice")],
                    SelectedUser = "alice",
                    Sessions =
                    [
                        new GreeterSessionItem("Sway", "Wayland"),
                        new GreeterSessionItem("GNOME", "Wayland"),
                    ],
                    SelectedSession = "Sway",
                });
                Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                window.Measure(new Size(1280, 800));
                window.Arrange(new Rect(0, 0, 1280, 800));
                window.UpdateLayout();
                Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                var sessionButton = greeter.View.FindControl<Button>("SessionButton")!;
                Assert.True(sessionButton.Bounds.Width > 0, "the session button has no layout");
                var buttonCenter = sessionButton.TranslatePoint(new Point(sessionButton.Bounds.Width / 2, sessionButton.Bounds.Height / 2), greeter.Root);
                Assert.NotNull(buttonCenter);
                greeter.MoveCursor(buttonCenter.Value - greeter.Cursor);
                greeter.Click();
                Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                window.Measure(new Size(1280, 800));
                window.Arrange(new Rect(0, 0, 1280, 800));
                window.UpdateLayout();
                Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                var list = greeter.View.FindControl<ListBox>("SessionList")!;
                var item = list.GetVisualDescendants().OfType<ListBoxItem>().ElementAt(1);
                Assert.True(item.Bounds.Width > 0, "the session row has no layout");
                var center = item.TranslatePoint(new Point(item.Bounds.Width / 2, item.Bounds.Height / 2), greeter.Root);
                Assert.NotNull(center);

                greeter.MoveCursor(center.Value - greeter.Cursor);
                greeter.Click();

                Assert.Equal(["GNOME"], selected);
                Assert.Equal(1, list.SelectedIndex);
            }
            finally
            {
                window.Close();
                greeter.Dispose();
            }
        });
    }

    [Fact]
    public async Task A_click_on_an_account_while_busy_changes_nothing()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var greeter = new DrmGreeter(new CompositionRoot(), report: null);
            var window = new Window { Content = greeter.Root, Width = 1280, Height = 800 };
            window.Show();
            try
            {
                var selected = new List<string>();
                greeter.View.UserSelected += selected.Add;
                greeter.View.Render(new GreeterSnapshot
                {
                    Users =
                    [
                        new GreeterUserItem("alice", "Alice"),
                        new GreeterUserItem("bob", "Bob"),
                    ],
                    SelectedUser = "alice",
                    Busy = true,
                });
                Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                window.Measure(new Size(1280, 800));
                window.Arrange(new Rect(0, 0, 1280, 800));
                window.UpdateLayout();
                Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                var list = greeter.View.FindControl<ListBox>("UserList")!;
                var item = list.GetVisualDescendants().OfType<ListBoxItem>().ElementAt(1);
                var center = item.TranslatePoint(new Point(item.Bounds.Width / 2, item.Bounds.Height / 2), greeter.Root);
                Assert.NotNull(center);

                greeter.MoveCursor(center.Value - greeter.Cursor);
                greeter.Click();

                Assert.Empty(selected);
                Assert.Equal(0, list.SelectedIndex);
            }
            finally
            {
                window.Close();
                greeter.Dispose();
            }
        });
    }

    [Fact]
    public async Task A_click_on_the_background_invokes_no_command()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var greeter = new DrmGreeter(new CompositionRoot(), report: null);
            var window = new Window { Content = greeter.Root, Width = 1280, Height = 800 };
            window.Show();
            try
            {
                var commands = new List<string>();
                greeter.View.CommandInvoked += commands.Add;

                greeter.MoveCursor(new Point(2, 2));
                greeter.Click();

                Assert.Empty(commands);
            }
            finally
            {
                window.Close();
                greeter.Dispose();
            }
        });
    }

    [Fact]
    public async Task The_pointer_starts_at_the_centre_of_the_screen()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var greeter = new DrmGreeter(new CompositionRoot(), report: null);
            var window = new Window { Content = greeter.Root, Width = 1280, Height = 800 };
            window.Show();
            try
            {
                Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();

                Assert.Equal(new Point(639, 399), greeter.Cursor);
            }
            finally
            {
                window.Close();
                greeter.Dispose();
            }
        });
    }

    [Fact]
    public async Task A_click_without_motion_hits_the_centre_not_the_corner()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var greeter = new DrmGreeter(new CompositionRoot(), report: null);
            var window = new Window { Content = greeter.Root, Width = 1280, Height = 800 };
            window.Show();
            try
            {
                var commands = new List<string>();
                greeter.View.CommandInvoked += commands.Add;
                Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();

                greeter.Click();

                Assert.True(greeter.Cursor.X > 1 && greeter.Cursor.Y > 1);
                Assert.Empty(commands);
            }
            finally
            {
                window.Close();
                greeter.Dispose();
            }
        });
    }

    [Fact]
    public async Task The_drm_root_holds_the_branded_view_over_the_background()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var greeter = new DrmGreeter(new CompositionRoot(), report: null);
            try
            {
                var panel = Assert.IsType<Panel>(greeter.Root);
                var view = Assert.Single(panel.Children.OfType<GreeterView>());
                Assert.IsType<ImageBrush>(panel.Background);
                Assert.False(greeter.Presenter.IsInitialized);
                Assert.NotNull(view.Content);
            }
            finally
            {
                greeter.Dispose();
            }
        });
    }
}
