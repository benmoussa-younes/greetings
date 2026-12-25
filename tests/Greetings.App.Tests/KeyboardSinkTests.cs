// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Controls;
using Greetings.App.Input;
using Greetings.App.Views;

namespace Greetings.App.Tests;

public sealed class KeyboardSinkTests
{
    [Fact]
    public async Task Typing_backspace_and_submit_drive_the_password_field()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var view = new GreeterView();
            var window = new Window { Content = view, Width = 1280, Height = 800 };
            window.Show();
            try
            {
                var submitted = 0;
                view.PasswordSubmitted += () => submitted += 1;

                view.Type("a");
                view.Type("é");
                Assert.Equal("aé", view.Password);

                view.Backspace();
                Assert.Equal("a", view.Password);

                view.Backspace();
                view.Backspace();
                Assert.Equal(string.Empty, view.Password);

                view.Submit();
                Assert.Equal(1, submitted);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task Backspace_removes_a_whole_text_element()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var view = new GreeterView();
            var window = new Window { Content = view, Width = 1280, Height = 800 };
            window.Show();
            try
            {
                view.Type("a😀");
                Assert.Equal("a😀", view.Password);

                view.Backspace();
                Assert.Equal("a", view.Password);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void The_event_decoder_reads_press_release_and_repeat()
    {
        Assert.Equal(
            (KeyboardBackend.EventKey, (ushort)30, 1),
            KeyboardBackend.Decode(Event(KeyboardBackend.EventKey, 30, 1), 0));
        Assert.Equal(
            (KeyboardBackend.EventKey, (ushort)30, 0),
            KeyboardBackend.Decode(Event(KeyboardBackend.EventKey, 30, 0), 0));
        Assert.Equal(
            (KeyboardBackend.EventKey, (ushort)30, 2),
            KeyboardBackend.Decode(Event(KeyboardBackend.EventKey, 30, 2), 0));
    }

    [Fact]
    public void A_repeat_posts_one_more_backspace_only_for_the_backspace_key()
    {
        var backspaces = 0;
        var backend = new KeyboardBackend([], () => new RecordingKeyboard(() => backspaces += 1), action => action());

        backend.Dispatch(Event(KeyboardBackend.EventKey, KeyboardBackend.BackspaceCode, 2), 0);
        Assert.Equal(1, backspaces);

        backend.Dispatch(Event(KeyboardBackend.EventKey, 30, 2), 0);
        Assert.Equal(1, backspaces);
    }

    [Fact]
    public async Task Up_and_down_choose_the_neighbouring_accounts()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var view = new GreeterView();
            var window = new Window { Content = view, Width = 1280, Height = 800 };
            window.Show();
            try
            {
                var snapshot = GreeterSnapshot.Empty with
                {
                    Users = [new GreeterUserItem("alice", "Alice"), new GreeterUserItem("bob", "Bob")],
                    SelectedUser = "alice",
                };
                view.Render(snapshot);
                var selected = new List<string>();
                view.UserSelected += name =>
                {
                    selected.Add(name);
                    view.Render(snapshot with { SelectedUser = name });
                };

                view.Navigate(GreeterKey.Down);
                Assert.Equal("bob", Assert.Single(selected));

                view.Navigate(GreeterKey.Up);
                Assert.Equal("alice", selected[1]);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task Escape_clears_the_field_and_cancels_a_confirmation()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var view = new GreeterView();
            var window = new Window { Content = view, Width = 1280, Height = 800 };
            window.Show();
            try
            {
                view.Type("typed");
                view.Navigate(GreeterKey.Escape);
                Assert.Equal(string.Empty, view.Password);

                view.Render(GreeterSnapshot.Empty with { Confirmation = "Restart the machine?" });
                var commands = new List<string>();
                view.CommandInvoked += commands.Add;
                view.Navigate(GreeterKey.Escape);
                Assert.Equal([GreeterCommandIds.Cancel], commands);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task Enter_cancels_when_a_confirmation_is_shown()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var view = new GreeterView();
            var window = new Window { Content = view, Width = 1280, Height = 800 };
            window.Show();
            try
            {
                var submitted = 0;
                view.PasswordSubmitted += () => submitted += 1;
                var commands = new List<string>();
                view.CommandInvoked += commands.Add;

                view.Render(GreeterSnapshot.Empty with { Confirmation = "Restart the machine?" });
                view.Submit();

                Assert.Equal(0, submitted);
                Assert.Equal([GreeterCommandIds.Cancel], commands);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task Left_and_right_choose_neighbouring_sessions()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var view = new GreeterView();
            var window = new Window { Content = view, Width = 1280, Height = 800 };
            window.Show();
            try
            {
                var sessions = new List<string>();
                view.SessionSelected += sessions.Add;
                var snapshot = new GreeterSnapshot
                {
                    Users = [new GreeterUserItem("alice", "Alice")],
                    SelectedUser = "alice",
                    Sessions =
                    [
                        new GreeterSessionItem("Sway", "Wayland"),
                        new GreeterSessionItem("GNOME", "Wayland"),
                    ],
                    SelectedSession = "Sway",
                };

                view.Render(snapshot);
                view.Navigate(GreeterKey.Right);
                view.Render(snapshot with { SelectedSession = "GNOME" });
                view.Navigate(GreeterKey.Left);

                Assert.Equal(["GNOME", "Sway"], sessions);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_caps_lock_line_appears_when_reported()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var view = new GreeterView();
            var window = new Window { Content = view, Width = 1280, Height = 800 };
            window.Show();
            try
            {
                Assert.False(view.CapsLockText.IsVisible);

                view.SetCapsLock(true);
                Assert.True(view.CapsLockText.IsVisible);

                view.SetCapsLock(false);
                Assert.False(view.CapsLockText.IsVisible);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task While_busy_the_sign_in_button_reads_signing_in_and_the_field_is_disabled()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var view = new GreeterView();
            var window = new Window { Content = view, Width = 1280, Height = 800 };
            window.Show();
            try
            {
                view.Render(GreeterSnapshot.Empty with { Busy = true });
                Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();

                Assert.False(view.SignInButton.IsEnabled);
                Assert.False(view.PasswordBox.IsEnabled);
                Assert.Equal("Signing in…", view.SignInButton.Content);

                view.Render(GreeterSnapshot.Empty with { Busy = false });
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                Assert.Equal("Sign in", view.SignInButton.Content);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task Tab_cycles_through_the_interactive_controls()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var view = new GreeterView();
            var window = new Window { Content = view, Width = 1280, Height = 800 };
            window.Show();
            try
            {
                view.Render(new GreeterSnapshot
                {
                    Users = [new GreeterUserItem("alice", "Alice"), new GreeterUserItem("bob", "Bob")],
                    SelectedUser = "alice",
                    Sessions =
                    [
                        new GreeterSessionItem("Sway", "Wayland"),
                        new GreeterSessionItem("GNOME", "Wayland"),
                    ],
                    SelectedSession = "Sway",
                });
                window.Measure(new Avalonia.Size(1280, 800));
                window.Arrange(new Avalonia.Rect(0, 0, 1280, 800));
                window.UpdateLayout();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                view.FocusPassword();
                Assert.True(view.FindControl<TextBox>("PasswordBox")!.IsFocused);

                view.Navigate(GreeterKey.Tab);
                Assert.True(view.FindControl<ListBox>("UserList")!.IsFocused);

                view.Navigate(GreeterKey.Tab);
                Assert.True(view.FindControl<Button>("SessionButton")!.IsFocused);

                view.Navigate(GreeterKey.Tab);
                Assert.True(view.FindControl<Button>("PowerButton")!.IsFocused);

                view.Navigate(GreeterKey.Tab);
                Assert.True(view.FindControl<TextBox>("PasswordBox")!.IsFocused);

                view.Navigate(GreeterKey.BackTab);
                Assert.True(view.FindControl<Button>("PowerButton")!.IsFocused);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task Tab_skips_the_rail_and_session_chip_when_they_are_hidden()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var view = new GreeterView();
            var window = new Window { Content = view, Width = 1280, Height = 800 };
            window.Show();
            try
            {
                view.Render(new GreeterSnapshot
                {
                    Users = [new GreeterUserItem("alice", "Alice")],
                    SelectedUser = "alice",
                    Sessions = [new GreeterSessionItem("Sway", "Wayland")],
                    SelectedSession = "Sway",
                });
                view.FocusPassword();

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
    public async Task Enter_opens_the_session_popover_and_arrows_browse_within_it()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var view = new GreeterView();
            var window = new Window { Content = view, Width = 1280, Height = 800 };
            window.Show();
            try
            {
                var snapshot = new GreeterSnapshot
                {
                    Users = [new GreeterUserItem("alice", "Alice")],
                    SelectedUser = "alice",
                    Sessions =
                    [
                        new GreeterSessionItem("Sway", "Wayland"),
                        new GreeterSessionItem("GNOME", "Wayland"),
                    ],
                    SelectedSession = "Sway",
                };
                var selected = new List<string>();
                view.SessionSelected += name =>
                {
                    selected.Add(name);
                    view.Render(snapshot with { SelectedSession = name });
                };
                view.Render(snapshot);
                view.FocusPassword();
                view.Navigate(GreeterKey.Tab);
                Assert.True(view.FindControl<Button>("SessionButton")!.IsFocused);

                view.Submit();
                Assert.True(view.FindControl<Border>("SessionPopover")!.IsVisible);

                view.Navigate(GreeterKey.Down);
                Assert.Equal(["GNOME"], selected);
                Assert.True(view.FindControl<Border>("SessionPopover")!.IsVisible);

                view.Submit();
                Assert.False(view.FindControl<Border>("SessionPopover")!.IsVisible);
                Assert.True(view.FindControl<TextBox>("PasswordBox")!.IsFocused);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task Enter_opens_the_power_popover_and_escape_closes_it()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var view = new GreeterView();
            var window = new Window { Content = view, Width = 1280, Height = 800 };
            window.Show();
            try
            {
                var commands = new List<string>();
                view.CommandInvoked += commands.Add;
                view.Render(new GreeterSnapshot
                {
                    Users = [new GreeterUserItem("alice", "Alice")],
                    SelectedUser = "alice",
                    Sessions = [new GreeterSessionItem("Sway", "Wayland")],
                    SelectedSession = "Sway",
                });
                view.FocusPassword();
                view.Navigate(GreeterKey.Tab);
                Assert.True(view.FindControl<Button>("PowerButton")!.IsFocused);

                view.Submit();
                Assert.True(view.FindControl<Border>("PowerPopover")!.IsVisible);
                Assert.False(view.FindControl<Button>("RestartButton")!.IsFocused);
                Assert.False(view.FindControl<Button>("PowerOffButton")!.IsFocused);

                view.Navigate(GreeterKey.Down);
                Assert.True(view.FindControl<Button>("RestartButton")!.IsFocused);
                view.Navigate(GreeterKey.Down);
                Assert.True(view.FindControl<Button>("PowerOffButton")!.IsFocused);

                view.Navigate(GreeterKey.Escape);
                Assert.False(view.FindControl<Border>("PowerPopover")!.IsVisible);
                Assert.True(view.FindControl<TextBox>("PasswordBox")!.IsFocused);
                Assert.Empty(commands);

                view.Navigate(GreeterKey.Tab);
                view.Submit();
                view.Navigate(GreeterKey.Down);
                view.Navigate(GreeterKey.Down);
                view.Submit();

                Assert.Equal([GreeterCommandIds.PowerOff], commands);
                Assert.False(view.FindControl<Border>("PowerPopover")!.IsVisible);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void The_xkb_keymap_maps_tab_shift_tab_and_escape_to_navigation()
    {
        var navigations = new List<GreeterKey>();
        var backend = new KeyboardBackend([], () => new NavigationKeyboard(navigations), action => action());
        Assert.True(backend.InitializeKeymap());

        backend.Dispatch(Event(KeyboardBackend.EventKey, 15, 1), 0);
        backend.Dispatch(Event(KeyboardBackend.EventKey, 15, 0), 0);
        Assert.Equal([GreeterKey.Tab], navigations);

        backend.Dispatch(Event(KeyboardBackend.EventKey, 42, 1), 0);
        backend.Dispatch(Event(KeyboardBackend.EventKey, 15, 1), 0);
        backend.Dispatch(Event(KeyboardBackend.EventKey, 15, 0), 0);
        backend.Dispatch(Event(KeyboardBackend.EventKey, 42, 0), 0);
        Assert.Equal([GreeterKey.Tab, GreeterKey.BackTab], navigations);

        backend.Dispatch(Event(KeyboardBackend.EventKey, 1, 1), 0);
        backend.Dispatch(Event(KeyboardBackend.EventKey, 1, 0), 0);
        Assert.Equal([GreeterKey.Tab, GreeterKey.BackTab, GreeterKey.Escape], navigations);
    }

    [Fact]
    public void Navigation_symbols_map_to_their_keys()
    {
        Assert.True(KeyboardBackend.TryMapNavigation(0xFF09, out var tab));
        Assert.Equal(GreeterKey.Tab, tab);
        Assert.True(KeyboardBackend.TryMapNavigation(0xFE20, out var backTab));
        Assert.Equal(GreeterKey.BackTab, backTab);
        Assert.True(KeyboardBackend.TryMapNavigation(0xFF52, out var up));
        Assert.Equal(GreeterKey.Up, up);
        Assert.False(KeyboardBackend.TryMapNavigation(0x61, out _));
    }

    private static byte[] Event(ushort type, ushort code, int value)
    {
        var buffer = new byte[24];
        BitConverter.TryWriteBytes(buffer.AsSpan(16, 2), type);
        BitConverter.TryWriteBytes(buffer.AsSpan(18, 2), code);
        BitConverter.TryWriteBytes(buffer.AsSpan(20, 4), value);
        return buffer;
    }

    private sealed class NavigationKeyboard(List<GreeterKey> navigations) : IGreeterKeyboard
    {
        public void Type(string text)
        {
        }

        public void Backspace()
        {
        }

        public void Submit()
        {
        }

        public void Navigate(GreeterKey key) => navigations.Add(key);

        public void SetCapsLock(bool enabled)
        {
        }
    }

    private sealed class RecordingKeyboard(Action onBackspace) : IGreeterKeyboard
    {
        public void Type(string text)
        {
        }

        public void Backspace() => onBackspace();

        public void Submit()
        {
        }

        public void Navigate(GreeterKey key)
        {
        }

        public void SetCapsLock(bool enabled)
        {
        }
    }
}
