// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Core.Results;
using Greetings.App.Branding;
using Greetings.App.Input;
using Greetings.App.Views;
using Greetings.Core.Branding;

namespace Greetings.App.Tests;

public sealed class GreeterViewTests
{
    [Fact]
    public async Task Every_field_of_the_snapshot_reaches_its_control()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                view.Render(Snapshot());

                Assert.Equal("Welcome", view.FindControl<TextBlock>("TitleText")!.Text);
                Assert.Equal("09:05", view.FindControl<TextBlock>("ClockText")!.Text);
                Assert.Equal("Saturday 12 December 2026", view.FindControl<TextBlock>("DateText")!.Text);
                Assert.Equal(2, view.FindControl<ListBox>("UserList")!.ItemCount);
                Assert.Equal(2, view.FindControl<ListBox>("SessionList")!.ItemCount);
                Assert.Equal("Battery 82 %", view.FindControl<TextBlock>("BatteryText")!.Text);
                Assert.False(view.FindControl<Border>("BatteryReadout")!.IsVisible);
                Assert.False(view.FindControl<Border>("Banner")!.IsVisible);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_banner_appears_only_when_a_message_is_published()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                view.Render(Snapshot(banner: "Authentication failed. Try again."));

                var banner = view.FindControl<Border>("Banner")!;
                Assert.True(banner.IsVisible);
                Assert.Equal("Authentication failed. Try again.", view.FindControl<TextBlock>("BannerText")!.Text);

                view.Render(Snapshot());

                Assert.False(banner.IsVisible);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_password_field_masks_what_is_typed()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                var field = view.FindControl<TextBox>("PasswordBox")!;

                field.Text = "secret-value";

                Assert.NotEqual('\0', field.PasswordChar);
                Assert.Equal("secret-value", view.Password);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task Typing_into_the_masked_field_keeps_the_real_characters()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                var field = view.FindControl<TextBox>("PasswordBox")!;
                field.Focus();

                window.KeyTextInput("s3cret-AZERTY");

                Assert.Equal("s3cret-AZERTY", view.Password);
                Assert.Equal("s3cret-AZERTY", field.Text);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_sign_in_button_publishes_the_authenticate_command()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                string? command = null;
                view.CommandInvoked += id => command = id;

                view.FindControl<Button>("SignInButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

                Assert.Equal(GreeterCommandIds.Authenticate, command);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task Enter_in_the_password_field_submits_the_password()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                var submitted = 0;
                view.PasswordSubmitted += () => submitted += 1;
                var field = view.FindControl<TextBox>("PasswordBox")!;

                field.Focus();
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);

                Assert.Equal(1, submitted);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task An_error_never_desynchronises_the_banner()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                view.ShowError(new CoreError("greetd.authentication_failed", "raw message"));
                view.Render(Snapshot());

                Assert.False(view.FindControl<Border>("Banner")!.IsVisible);
                Assert.True(string.IsNullOrEmpty(view.FindControl<TextBlock>("BannerText")!.Text));
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task Selecting_another_account_publishes_its_name()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                string? selected = null;
                view.UserSelected += name => selected = name;
                view.Render(Snapshot());

                view.FindControl<ListBox>("UserList")!.SelectedIndex = 1;

                Assert.Equal("bob", selected);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task Selecting_another_session_publishes_its_name()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                string? selected = null;
                view.SessionSelected += name => selected = name;
                view.Render(Snapshot());

                view.FindControl<ListBox>("SessionList")!.SelectedIndex = 1;

                Assert.Equal("XFCE", selected);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_session_selector_hides_when_only_one_session_is_installed()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                view.Render(Snapshot());
                Settle(window);
                Assert.True(view.FindControl<Button>("SessionButton")!.IsEffectivelyVisible);
                Assert.False(view.FindControl<Border>("SessionPopover")!.IsVisible);

                view.Render(Snapshot() with
                {
                    Sessions = [new GreeterSessionItem("Sway", "Wayland")],
                    SelectedSession = "Sway",
                });
                Settle(window);

                Assert.False(view.FindControl<Button>("SessionButton")!.IsEffectivelyVisible);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task Rendering_a_selection_does_not_publish_it_back()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                var selections = 0;
                view.UserSelected += _ => selections += 1;

                view.Render(Snapshot());

                Assert.Equal(0, selections);
                Assert.Equal(0, view.FindControl<ListBox>("UserList")!.SelectedIndex);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task An_idle_greeter_enables_the_sign_in_button()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                view.Render(Snapshot());

                Assert.True(view.FindControl<Button>("SignInButton")!.IsEnabled);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_power_buttons_publish_their_commands()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                var commands = new List<string>();
                view.CommandInvoked += command => commands.Add(command);

                view.FindControl<Button>("RestartButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                view.FindControl<Button>("PowerOffButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

                Assert.Equal([GreeterCommandIds.Reboot, GreeterCommandIds.PowerOff], commands);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_confirmation_row_asks_and_publishes_confirm_or_cancel()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                var commands = new List<string>();
                view.CommandInvoked += command => commands.Add(command);

                view.Render(Snapshot());
                Settle(window);
                var card = view.FindControl<Border>("CardBorder")!;
                var before = card.TranslatePoint(new Point(0, 0), view);

                Assert.False(view.FindControl<Border>("Confirmation")!.IsVisible);
                view.Render(Snapshot() with { Confirmation = "Shut down the machine?", ConfirmLabel = "Shut down now" });
                Settle(window);

                Assert.True(view.FindControl<Border>("Confirmation")!.IsVisible);
                Assert.Equal("Shut down the machine?", view.FindControl<TextBlock>("ConfirmationText")!.Text);
                Assert.Equal("Shut down now", view.FindControl<Button>("ConfirmButton")!.Content);
                Assert.True(view.FindControl<Button>("CancelButton")!.IsFocused);
                Assert.Equal(before, card.TranslatePoint(new Point(0, 0), view));

                view.FindControl<Button>("ConfirmButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                view.FindControl<Button>("CancelButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

                Assert.Equal([GreeterCommandIds.Confirm, GreeterCommandIds.Cancel], commands);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task A_busy_greeter_disables_the_sign_in_button()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                view.Render(Snapshot() with { Busy = true });

                Assert.False(view.FindControl<Button>("SignInButton")!.IsEnabled);
                Assert.False(view.FindControl<Button>("RestartButton")!.IsEnabled);
                Assert.False(view.FindControl<Button>("PowerOffButton")!.IsEnabled);
                Assert.False(view.FindControl<ListBox>("UserList")!.IsEnabled);
                Assert.False(view.FindControl<ListBox>("SessionList")!.IsEnabled);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_branding_sets_the_colours_and_the_logo()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                using var logo = BrandingAssets.LoadLogo(BrandingConfig.Default);
                using var badge = BrandingAssets.LoadBadge(BrandingConfig.Default);
                view.ApplyBranding(BrandingConfig.Default with { Accent = BrandingColor.FromRgb(0x11, 0x22, 0x33) }, logo.Image, badge.Image);

                var accent = Assert.IsType<SolidColorBrush>(view.Resources["GreeterAccent"]);
                Assert.Equal(Color.FromRgb(0x11, 0x22, 0x33), accent.Color);
                Assert.NotNull(view.FindControl<Image>("LogoImage")!.Source);
                Assert.NotNull(view.FindControl<Image>("BadgeImage")!.Source);
                Assert.Equal("Workstation Edition", view.FindControl<TextBlock>("EditionText")!.Text);
                Assert.Equal("- DEBIAN · SYSTEMD · WAYLAND · GNOME", view.FindControl<TextBlock>("EditionDetailText")!.Text);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_reveal_button_toggles_masking_and_resets_with_the_password()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                var field = view.FindControl<TextBox>("PasswordBox")!;
                var reveal = view.FindControl<Button>("RevealButton")!;
                field.Text = "secret-value";

                reveal.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal('\0', field.PasswordChar);
                Assert.Equal("Hide", reveal.Content);

                reveal.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal('●', field.PasswordChar);
                Assert.Equal("Show", reveal.Content);

                reveal.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                view.ClearPassword();
                Assert.Equal('●', field.PasswordChar);
                Assert.Equal("Show", reveal.Content);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_battery_line_is_hidden_when_the_host_has_no_battery()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                view.Render(Snapshot() with { BatteryLine = null });
                Settle(window);

                Assert.False(view.FindControl<Button>("BatteryButton")!.IsEffectivelyVisible);
                Assert.False(view.FindControl<Border>("BatteryReadout")!.IsVisible);

                view.Render(Snapshot());
                Settle(window);

                Assert.True(view.FindControl<Button>("BatteryButton")!.IsEffectivelyVisible);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_branding_picks_a_contrasting_foreground_for_the_accent()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                using var logo = BrandingAssets.LoadLogo(BrandingConfig.Default);
                view.ApplyBranding(BrandingConfig.Default with { Accent = BrandingColor.FromRgb(0x10, 0xB9, 0x81) }, logo.Image);
                Assert.Equal(
                    Color.FromRgb(0x02, 0x0D, 0x09),
                    Assert.IsType<SolidColorBrush>(view.Resources["GreeterOnAccent"]).Color);

                view.ApplyBranding(BrandingConfig.Default with { Accent = BrandingColor.FromRgb(0x05, 0x2E, 0x16) }, logo.Image);
                Assert.Equal(
                    Color.FromRgb(0xFF, 0xFF, 0xFF),
                    Assert.IsType<SolidColorBrush>(view.Resources["GreeterOnAccent"]).Color);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_busy_state_shows_the_spinner_without_darkening_the_controls()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                view.Render(Snapshot() with { Busy = true });
                Settle(window);

                var signIn = view.FindControl<Button>("SignInButton")!;
                var presenter = signIn.GetVisualDescendants().OfType<ContentPresenter>().First();
                var field = view.FindControl<TextBox>("PasswordBox")!;
                var border = field.GetVisualDescendants().OfType<Border>().First(candidate => candidate.Name == "PART_BorderElement");

                Assert.True(view.FindControl<Avalonia.Controls.Shapes.Path>("BusySpinner")!.IsVisible);
                Assert.Equal(1, signIn.Opacity);
                Assert.Equal(1, field.Opacity);
                Assert.Equal(Color.FromRgb(0x10, 0xB9, 0x81), Assert.IsType<SolidColorBrush>(presenter.Background).Color);
                Assert.Equal(Color.FromRgb(0x02, 0x0D, 0x09), Assert.IsType<SolidColorBrush>(presenter.Foreground).Color);
                Assert.Equal(Color.FromRgb(0x1E, 0x33, 0x2D), Assert.IsType<SolidColorBrush>(border.Background).Color);
                Assert.Equal(Color.FromRgb(0x5F, 0x7A, 0x71), Assert.IsType<SolidColorBrush>(border.BorderBrush).Color);

                view.Render(Snapshot());
                Settle(window);
                Assert.False(view.FindControl<Avalonia.Controls.Shapes.Path>("BusySpinner")!.IsVisible);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_caps_lock_warning_is_driven_by_the_backend()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                var warning = view.FindControl<TextBlock>("CapsLockText")!;
                Assert.False(warning.IsVisible);

                view.SetCapsLock(true);
                Assert.True(warning.IsVisible);

                view.SetCapsLock(false);
                Assert.False(warning.IsVisible);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task An_error_is_shown_immediately_in_the_banner()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                view.Render(Snapshot(banner: "Authentication failed. Try again."));

                Assert.True(view.FindControl<Border>("Banner")!.IsVisible);
                Assert.Equal("Authentication failed. Try again.", view.FindControl<TextBlock>("BannerText")!.Text);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task Clearing_the_password_empties_the_field()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                view.FindControl<TextBox>("PasswordBox")!.Text = "secret-value";

                view.ClearPassword();

                Assert.Equal(string.Empty, view.Password);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_password_field_is_visible_against_the_scrim_and_lights_up_on_focus()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                view.Render(Snapshot());
                Settle(window);

                var field = view.FindControl<TextBox>("PasswordBox")!;
                var border = field.GetVisualDescendants().OfType<Border>().First(candidate => candidate.Name == "PART_BorderElement");
                Assert.Equal(Color.FromRgb(0x1E, 0x33, 0x2D), Assert.IsType<SolidColorBrush>(field.Background).Color);
                Assert.Equal(Color.FromRgb(0x1E, 0x33, 0x2D), Assert.IsType<SolidColorBrush>(border.Background).Color);
                Assert.Equal(Color.FromRgb(0x5F, 0x7A, 0x71), Assert.IsType<SolidColorBrush>(border.BorderBrush).Color);

                Assert.True(field.Focus());
                Settle(window);

                Assert.Equal(Color.FromRgb(0x10, 0xB9, 0x81), Assert.IsType<SolidColorBrush>(border.BorderBrush).Color);
                Assert.Equal(2, border.BorderThickness.Left);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_password_placeholder_stays_light_in_the_field()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                view.Render(Snapshot());
                Settle(window);

                var field = view.FindControl<TextBox>("PasswordBox")!;
                var placeholder = field.GetVisualDescendants().OfType<TextBlock>()
                    .FirstOrDefault(candidate => candidate.Name == "PART_Placeholder");
                Assert.NotNull(placeholder);
                Assert.Equal(Color.FromRgb(0xF5, 0xF7, 0xFA), Assert.IsType<SolidColorBrush>(placeholder!.Foreground).Color);
                Assert.Equal(Color.FromRgb(0xF5, 0xF7, 0xFA), Assert.IsType<SolidColorBrush>(field.PlaceholderForeground).Color);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task Hovering_a_power_button_lights_it_up()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                view.Render(Snapshot());
                Settle(window);

                var power = view.FindControl<Button>("PowerButton")!;
                Assert.Equal(Color.FromRgb(0xA3, 0xB8, 0xB0), Assert.IsType<SolidColorBrush>(power.Foreground).Color);

                view.SetHover("PowerButton");
                Settle(window);

                Assert.Equal(Color.FromRgb(0x14, 0x23, 0x1F), Assert.IsType<SolidColorBrush>(power.Background).Color);
                Assert.Equal(Color.FromRgb(0xF5, 0xF7, 0xFA), Assert.IsType<SolidColorBrush>(power.Foreground).Color);

                view.SetHover(null);
                Settle(window);

                Assert.Equal(Color.FromRgb(0xA3, 0xB8, 0xB0), Assert.IsType<SolidColorBrush>(power.Foreground).Color);

                power.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Settle(window);
                var restart = view.FindControl<Button>("RestartButton")!;
                var powerOff = view.FindControl<Button>("PowerOffButton")!;
                Assert.True(view.FindControl<Border>("PowerPopover")!.IsVisible);
                Assert.True(restart.IsEffectivelyVisible);
                Assert.True(powerOff.IsEffectivelyVisible);

                view.SetHover("RestartButton");
                Settle(window);

                Assert.Equal(Color.FromRgb(0x16, 0x30, 0x2A), Assert.IsType<SolidColorBrush>(restart.Background).Color);

                view.SetHover("PowerOffButton");
                Settle(window);

                Assert.Equal(Color.FromRgb(0x16, 0x30, 0x2A), Assert.IsType<SolidColorBrush>(powerOff.Background).Color);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_handover_fade_hides_the_pointer_and_can_reset()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                var started = 0;
                var reset = 0;
                view.HandoverStarted += () => started += 1;
                view.HandoverReset += () => reset += 1;
                view.Render(Snapshot());

                view.FadeOutAsync(TimeSpan.Zero, CancellationToken.None).GetAwaiter().GetResult();

                Assert.Equal(1, started);
                Assert.Equal(0, view.FindControl<Grid>("HandoverContent")!.Opacity);

                view.ResetHandover();

                Assert.Equal(1, reset);
                Assert.Equal(1, view.FindControl<Grid>("HandoverContent")!.Opacity);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_selected_user_identity_follows_the_selection_and_the_rail_appears_only_for_multiple_users()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                view.Render(Snapshot());
                Settle(window);

                Assert.True(view.FindControl<ListBox>("UserList")!.IsEffectivelyVisible);
                Assert.Equal("Alice", view.FindControl<TextBlock>("SelectedUserName")!.Text);
                Assert.Equal("alice", view.FindControl<TextBlock>("SelectedUserAccount")!.Text);

                view.Render(Snapshot() with { SelectedUser = "bob" });
                Settle(window);

                Assert.Equal("Bob", view.FindControl<TextBlock>("SelectedUserName")!.Text);
                Assert.Equal("bob", view.FindControl<TextBlock>("SelectedUserAccount")!.Text);

                view.Render(Snapshot() with
                {
                    Users = [new GreeterUserItem("alice", "Alice")],
                    SelectedUser = "alice",
                });
                Settle(window);

                Assert.False(view.FindControl<ListBox>("UserList")!.IsEffectivelyVisible);
                Assert.Equal("Alice", view.FindControl<TextBlock>("SelectedUserName")!.Text);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_session_popover_opens_publishes_the_choice_and_closes()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                string? selected = null;
                view.SessionSelected += name => selected = name;
                view.Render(Snapshot());
                Settle(window);

                view.FindControl<Button>("SessionButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Settle(window);

                Assert.True(view.FindControl<Border>("SessionPopover")!.IsVisible);

                view.FindControl<ListBox>("SessionList")!.SelectedIndex = 1;

                Assert.Equal("XFCE", selected);
                Assert.False(view.FindControl<Border>("SessionPopover")!.IsVisible);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task Four_sessions_fit_in_the_session_popover_without_widening_the_card()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                view.Render(Snapshot() with
                {
                    Sessions =
                    [
                        new GreeterSessionItem("Sway", "Wayland"),
                        new GreeterSessionItem("GNOME", "Wayland"),
                        new GreeterSessionItem("XFCE", "X11"),
                        new GreeterSessionItem("GNOME on Xorg", "X11"),
                    ],
                    SelectedSession = "Sway",
                });
                Settle(window);

                view.FindControl<Button>("SessionButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Settle(window);

                var card = view.FindControl<Border>("CardBorder")!;
                var popover = view.FindControl<Border>("SessionPopover")!;
                var list = view.FindControl<ListBox>("SessionList")!;
                Assert.True(card.Bounds.Width <= 420.1, $"the card widened to {card.Bounds.Width}");
                Assert.True(popover.Bounds.Width > 0, "the session popover has no layout");
                Assert.Equal(4, list.ItemCount);
                Assert.All(list.GetVisualDescendants().OfType<ListBoxItem>(), item => Assert.True(item.Bounds.Width > 0));
                var right = popover.TranslatePoint(new Point(popover.Bounds.Width, 0), view);
                Assert.NotNull(right);
                Assert.True(right.Value.X <= view.Bounds.Width + 0.1, "the session popover leaves the view");
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_power_button_opens_the_popover_and_publishes_the_chosen_action()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                var commands = new List<string>();
                view.CommandInvoked += commands.Add;
                view.Render(Snapshot());
                Settle(window);

                var power = view.FindControl<Button>("PowerButton")!;
                Assert.False(view.FindControl<Border>("PowerPopover")!.IsVisible);

                power.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Settle(window);
                Assert.True(view.FindControl<Border>("PowerPopover")!.IsVisible);

                view.FindControl<Button>("PowerOffButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Settle(window);

                Assert.Equal([GreeterCommandIds.PowerOff], commands);
                Assert.False(view.FindControl<Border>("PowerPopover")!.IsVisible);

                power.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Settle(window);
                view.FindControl<Button>("RestartButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

                Assert.Equal([GreeterCommandIds.PowerOff, GreeterCommandIds.Reboot], commands);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_session_popover_opens_below_the_chip_and_does_not_cover_it()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                view.Render(Snapshot() with
                {
                    Users =
                    [
                        new GreeterUserItem("alice", "Alice"),
                        new GreeterUserItem("bob", "Bob"),
                        new GreeterUserItem("carol", "Carol"),
                    ],
                    Sessions =
                    [
                        new GreeterSessionItem("S1", "Wayland"),
                        new GreeterSessionItem("S2", "Wayland"),
                        new GreeterSessionItem("S3", "Wayland"),
                        new GreeterSessionItem("S4", "Wayland"),
                        new GreeterSessionItem("S5", "X11"),
                        new GreeterSessionItem("S6", "X11"),
                    ],
                    SelectedSession = "S1",
                });
                Settle(window);
                var chip = view.FindControl<Button>("SessionButton")!;
                var popover = view.FindControl<Border>("SessionPopover")!;

                for (var attempt = 0; attempt < 2; attempt++)
                {
                    chip.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Settle(window);

                    Assert.True(popover.IsVisible);
                    var chipTop = chip.TranslatePoint(new Point(0, 0), view);
                    var chipBottom = chip.TranslatePoint(new Point(0, chip.Bounds.Height), view);
                    var popoverTop = popover.TranslatePoint(new Point(0, 0), view);
                    var popoverBottom = popover.TranslatePoint(new Point(0, popover.Bounds.Height), view);
                    Assert.NotNull(chipTop);
                    Assert.NotNull(chipBottom);
                    Assert.NotNull(popoverTop);
                    Assert.NotNull(popoverBottom);
                    Assert.True(
                        popoverTop.Value.Y >= chipBottom.Value.Y || popoverBottom.Value.Y <= chipTop.Value.Y,
                        $"the session popover covers the chip: chip={chipTop.Value.Y}..{chipBottom.Value.Y} popover={popoverTop.Value.Y}..{popoverBottom.Value.Y}");
                    Assert.True(
                        popoverTop.Value.Y >= 0 && popoverBottom.Value.Y <= view.Bounds.Height,
                        $"the session popover leaves the view: popover={popoverTop.Value.Y}..{popoverBottom.Value.Y} view={view.Bounds.Height}");
                    var chipCenter = chip.TranslatePoint(new Point(chip.Bounds.Width / 2, chip.Bounds.Height / 2), view);
                    Assert.NotNull(chipCenter);
                    var hit = view.InputHitTest(chipCenter.Value) as Control;
                    Assert.Same(chip, hit as Button ?? hit?.FindAncestorOfType<Button>());

                    chip.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Assert.False(popover.IsVisible);
                }
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task Tab_after_focusing_a_rail_item_continues_from_the_rail()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                view.Render(Snapshot());
                Settle(window);
                var list = view.FindControl<ListBox>("UserList")!;
                var items = list.GetVisualDescendants().OfType<ListBoxItem>().ToArray();
                Assert.True(items[1].Focus());

                view.Navigate(GreeterKey.Tab);
                Assert.True(view.FindControl<Button>("SessionButton")!.IsFocused);

                Assert.True(items[0].Focus());
                view.Navigate(GreeterKey.BackTab);
                Assert.True(view.FindControl<TextBox>("PasswordBox")!.IsFocused);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task Native_tab_shift_tab_and_escape_follow_the_greeter_keyboard_model()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                view.Render(Snapshot());
                Settle(window);
                var field = view.FindControl<TextBox>("PasswordBox")!;
                Assert.True(field.Focus());

                window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                Assert.True(view.FindControl<ListBox>("UserList")!.IsFocused);

                window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                Assert.True(view.FindControl<Button>("SessionButton")!.IsFocused);

                window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                Assert.True(view.FindControl<Button>("PowerButton")!.IsFocused);

                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                Assert.True(view.FindControl<Border>("PowerPopover")!.IsVisible);
                Assert.False(view.FindControl<Button>("RestartButton")!.IsFocused);

                window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                Assert.False(view.FindControl<Border>("PowerPopover")!.IsVisible);
                Assert.True(field.IsFocused);

                window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                window.KeyPress(Key.Tab, RawInputModifiers.Shift, PhysicalKey.Tab, null);
                Assert.True(view.FindControl<Button>("SessionButton")!.IsFocused);

                view.Type("secret");
                view.FindControl<Button>("SessionButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Settle(window);
                Assert.True(view.FindControl<Border>("SessionPopover")!.IsVisible);

                window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                Assert.False(view.FindControl<Border>("SessionPopover")!.IsVisible);
                Assert.Equal("secret", view.Password);

                window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                Assert.Equal(string.Empty, view.Password);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_status_stack_orders_the_glyphs_left_of_power_and_hides_absent_hardware()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                view.Render(StatusSnapshot());
                Settle(window);
                var bar = view.FindControl<StackPanel>("StatusBar")!;
                Assert.Equal(12, bar.Spacing);
                var buttons = bar.Children.OfType<Button>().ToArray();
                Assert.Equal(
                    ["NetworkButton", "BrightnessButton", "AudioButton", "BatteryButton", "PowerButton"],
                    buttons.Select(button => button.Name));
                Assert.All(buttons, button =>
                {
                    Assert.True(button.Bounds.Width > 0);
                    var content = Assert.IsAssignableFrom<Control>(button.Content);
                    Assert.Equal(22, content.Bounds.Width);
                    Assert.Equal(22, content.Bounds.Height);
                    var center = content.TranslatePoint(new Point(0, content.Bounds.Height / 2), button);
                    Assert.NotNull(center);
                    Assert.Equal(button.Bounds.Height / 2, center.Value.Y, precision: 1);
                    var path = content as Avalonia.Controls.Shapes.Path ?? content.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single(candidate => candidate.IsVisible);
                    var ink = path.Data!.GetRenderBounds(new Pen(path.Stroke, path.StrokeThickness));
                    var inkCenter = ink.Y + (ink.Height / 2);
                    Assert.InRange(inkCenter, 10.0, 12.0);
                });
                var xs = buttons.Select(button => button.TranslatePoint(new Point(0, 0), view)!.Value.X).ToArray();
                Assert.Equal(xs.OrderBy(x => x), xs);

                view.Render(StatusSnapshot() with
                {
                    ShowNetwork = false,
                    BrightnessPercent = null,
                    AudioPercent = null,
                    BatteryLine = null,
                });
                Settle(window);

                Assert.False(view.FindControl<Button>("NetworkButton")!.IsEffectivelyVisible);
                Assert.False(view.FindControl<Button>("BrightnessButton")!.IsEffectivelyVisible);
                Assert.False(view.FindControl<Button>("AudioButton")!.IsEffectivelyVisible);
                Assert.False(view.FindControl<Button>("BatteryButton")!.IsEffectivelyVisible);
                Assert.True(view.FindControl<Button>("PowerButton")!.IsEffectivelyVisible);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_battery_glyph_shows_percent_and_status_on_hover()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                view.Render(StatusSnapshot());
                Settle(window);
                var readout = view.FindControl<Border>("BatteryReadout")!;
                Assert.False(readout.IsVisible);

                view.SetHover("BatteryButton");
                Settle(window);
                Assert.True(readout.IsVisible);
                Assert.Equal("Battery 80 % · charging", view.FindControl<TextBlock>("BatteryText")!.Text);

                view.SetHover("PowerButton");
                Settle(window);
                Assert.False(readout.IsVisible);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_network_glyph_shows_the_ssid_or_ethernet_name_on_hover()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                view.Render(StatusSnapshot() with { NetworkLine = "Wi-Fi · Fibre_MarocTelecom_5G" });
                Settle(window);
                var readout = view.FindControl<Border>("NetworkReadout")!;
                Assert.False(readout.IsVisible);

                view.SetHover("NetworkButton");
                Settle(window);
                Assert.True(readout.IsVisible);
                Assert.Equal("Wi-Fi · Fibre_MarocTelecom_5G", view.FindControl<TextBlock>("NetworkText")!.Text);
                Assert.False(view.FindControl<Border>("BatteryReadout")!.IsVisible);

                view.SetHover("BatteryButton");
                Settle(window);
                Assert.False(readout.IsVisible);
                Assert.True(view.FindControl<Border>("BatteryReadout")!.IsVisible);

                view.Render(StatusSnapshot() with { NetworkIsWireless = false, NetworkLine = "Ethernet · enp4s0" });
                Settle(window);
                view.SetHover("NetworkButton");
                Assert.Equal("Ethernet · enp4s0", view.FindControl<TextBlock>("NetworkText")!.Text);

                view.Render(StatusSnapshot() with { ShowNetwork = false, NetworkLine = null });
                Settle(window);
                view.SetHover("NetworkButton");
                Assert.False(readout.IsVisible);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task Native_pointer_hover_shows_and_hides_the_battery_and_network_readouts()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                view.Render(StatusSnapshot() with { NetworkLine = "Wi-Fi · Cafe" });
                Settle(window);
                var battery = view.FindControl<Button>("BatteryButton")!;
                var network = view.FindControl<Button>("NetworkButton")!;
                var batteryPoint = battery.TranslatePoint(new Point(battery.Bounds.Width / 2, battery.Bounds.Height / 2), window);
                var networkPoint = network.TranslatePoint(new Point(network.Bounds.Width / 2, network.Bounds.Height / 2), window);
                Assert.NotNull(batteryPoint);
                Assert.NotNull(networkPoint);

                window.MouseMove(batteryPoint.Value, RawInputModifiers.None);
                Settle(window);
                Assert.True(view.FindControl<Border>("BatteryReadout")!.IsVisible);
                Assert.False(view.FindControl<Border>("NetworkReadout")!.IsVisible);

                window.MouseMove(networkPoint.Value, RawInputModifiers.None);
                Settle(window);
                Assert.True(view.FindControl<Border>("NetworkReadout")!.IsVisible);
                Assert.False(view.FindControl<Border>("BatteryReadout")!.IsVisible);

                window.MouseMove(new Point(2, 2), RawInputModifiers.None);
                Settle(window);
                Assert.False(view.FindControl<Border>("NetworkReadout")!.IsVisible);
                Assert.False(view.FindControl<Border>("BatteryReadout")!.IsVisible);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_brightness_and_audio_popovers_set_percent_from_slider_and_keyboard()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                var brightness = new List<int>();
                var audio = new List<int>();
                view.BrightnessChanged += brightness.Add;
                view.AudioChanged += audio.Add;
                view.Render(StatusSnapshot());
                Settle(window);

                view.FindControl<Button>("BrightnessButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Settle(window);
                Assert.True(view.FindControl<Border>("BrightnessPopover")!.IsVisible);
                Assert.Equal("60 %", view.FindControl<TextBlock>("BrightnessValue")!.Text);
                Assert.Equal(5, view.FindControl<Slider>("BrightnessSlider")!.Minimum);
                view.FindControl<Slider>("BrightnessSlider")!.Value = 75;
                Assert.Equal([75], brightness);

                view.Render(StatusSnapshot() with { BrightnessPercent = 75 });
                Settle(window);
                view.Navigate(GreeterKey.Left);
                Assert.Equal([75, 70], brightness);
                view.Render(StatusSnapshot() with { BrightnessPercent = 70 });
                view.Navigate(GreeterKey.Right);
                Assert.Equal([75, 70, 75], brightness);
                view.Navigate(GreeterKey.Escape);
                Assert.False(view.FindControl<Border>("BrightnessPopover")!.IsVisible);

                view.FindControl<Button>("AudioButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Settle(window);
                Assert.True(view.FindControl<Border>("AudioPopover")!.IsVisible);
                Assert.False(view.FindControl<Border>("BrightnessPopover")!.IsVisible);
                Assert.Equal(0, view.FindControl<Slider>("AudioSlider")!.Minimum);
                view.FindControl<Slider>("AudioSlider")!.Value = 25;
                Assert.Equal([25], audio);
                view.Render(StatusSnapshot() with { AudioPercent = 25 });
                view.Navigate(GreeterKey.Left);
                Assert.Equal([25, 20], audio);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task Tab_includes_the_visible_status_glyphs_before_power()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (window, view) = Host();
            try
            {
                view.Render(StatusSnapshot() with
                {
                    Users = [new GreeterUserItem("alice", "Alice")],
                    SelectedUser = "alice",
                });
                Settle(window);
                view.FocusPassword();

                view.Navigate(GreeterKey.Tab);
                Assert.True(view.FindControl<Button>("SessionButton")!.IsFocused);
                view.Navigate(GreeterKey.Tab);
                Assert.True(view.FindControl<Button>("BrightnessButton")!.IsFocused);
                view.Navigate(GreeterKey.Tab);
                Assert.True(view.FindControl<Button>("AudioButton")!.IsFocused);
                view.Navigate(GreeterKey.Tab);
                Assert.True(view.FindControl<Button>("PowerButton")!.IsFocused);
                view.Navigate(GreeterKey.Tab);
                Assert.True(view.FindControl<TextBox>("PasswordBox")!.IsFocused);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Session_labels_do_not_repeat_the_kind()
    {
        Assert.Equal("GNOME · Wayland", new GreeterSessionItem("GNOME", "Wayland").Label);
        Assert.Equal("Sway · Wayland", new GreeterSessionItem("Sway", "Wayland").Label);
        Assert.Equal("GNOME on Xorg", new GreeterSessionItem("GNOME on Xorg", "X11").Label);
    }

    private static void Settle(Window window)
    {
        window.Measure(new Size(1280, 800));
        window.Arrange(new Rect(0, 0, 1280, 800));
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static (Window Window, GreeterView View) Host()
    {
        var view = new GreeterView();
        var window = new Window { Content = view, Width = 1280, Height = 800 };
        window.Show();
        return (window, view);
    }

    private static GreeterSnapshot StatusSnapshot() => Snapshot() with
    {
        BatteryLine = "Battery 80 % · charging",
        ShowNetwork = true,
        NetworkIsWireless = true,
        NetworkLine = "Wi-Fi connected",
        BrightnessPercent = 60,
        AudioPercent = 40,
    };

    private static GreeterSnapshot Snapshot(string? banner = null) => new()
    {
        Title = "Welcome",
        Clock = "09:05",
        Date = "Saturday 12 December 2026",
        Users =
        [
            new GreeterUserItem("alice", "Alice"),
            new GreeterUserItem("bob", "Bob"),
        ],
        SelectedUser = "alice",
        Sessions =
        [
            new GreeterSessionItem("Sway", "Wayland"),
            new GreeterSessionItem("XFCE", "X11"),
        ],
        SelectedSession = "Sway",
        BatteryLine = "Battery 82 %",
        Banner = banner,
    };
}
