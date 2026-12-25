// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;
using Greetings.App.Presenters;
using Greetings.App.Tests.Fakes;
using Greetings.App.Views;
using Greetings.Core.Adapters;
using Greetings.Core.Branding;
using Greetings.Core.Control;
using Greetings.Core.Greetd;
using Greetings.Core.Models;

namespace Greetings.App.Tests;

public sealed class GreeterPresenterTests
{
    private const string SecretPrompt =
        """{"type":"auth_message","auth_message_type":"secret","auth_message":"Password: "}""";

    private const string Accepted = """{"type":"success"}""";

    private const string Rejected = """{"type":"error","error_type":"auth_error","description":"Authentication failed"}""";

    private static readonly DateTimeOffset Noon = new(2026, 12, 12, 9, 5, 0, TimeSpan.Zero);

    [Fact]
    public async Task The_first_account_and_its_remembered_session_are_selected()
    {
        var harness = NewHarness();
        harness.LastSessions.Write("alice", "Sway");

        await harness.Presenter.InitializeAsync();

        Assert.Equal("alice", harness.View.Last.SelectedUser);
        Assert.Equal("Sway", harness.View.Last.SelectedSession);
        Assert.Equal(["alice", "bob"], harness.View.Last.Users.Select(user => user.Name));
        Assert.Equal(["Sway", "GNOME"], harness.View.Last.Sessions.Select(session => session.Name));
    }

    [Fact]
    public async Task A_chosen_account_brings_its_own_session()
    {
        var harness = NewHarness();
        harness.LastSessions.Write("bob", "GNOME");
        await harness.Presenter.InitializeAsync();

        harness.View.ChooseUser("bob");
        await WaitUntilAsync(() => harness.View.Last.SelectedUser == "bob");

        Assert.Equal("GNOME", harness.View.Last.SelectedSession);
    }

    [Fact]
    public async Task A_chosen_session_starts_with_the_accounts_password()
    {
        var harness = NewHarness(SecretPrompt, Accepted, Accepted);
        var started = false;
        harness.Presenter.SessionStarted += () => started = true;
        await harness.Presenter.InitializeAsync();
        harness.View.ChooseSession("GNOME");
        await WaitUntilAsync(() => harness.View.Last.SelectedSession == "GNOME");
        harness.View.Password = "secret-value";

        harness.View.Submit();
        await WaitUntilAsync(() => started);

        Assert.Contains(
            """{"type":"start_session","cmd":["gnome-session"],"env":["XDG_CURRENT_DESKTOP=GNOME","XDG_SESSION_DESKTOP=gnome","XDG_SESSION_TYPE=wayland"]}""",
            harness.Channel.Written);
        Assert.Equal("GNOME", harness.LastSessions.Read("alice").Value);
    }

    [Fact]
    public async Task A_removed_session_falls_back_when_the_session_closes()
    {
        var harness = NewHarness();
        harness.LastSessions.Write("alice", "GNOME");
        await harness.Presenter.InitializeAsync();
        Assert.Equal("GNOME", harness.View.Last.SelectedSession);
        harness.Sessions.SetSessions(
            new GreeterSession("Sway", ["sway"], GreeterSessionKind.Wayland, "sway.desktop", "Sway"));

        await harness.Presenter.ResumeAsync();

        Assert.Equal(["Sway"], harness.View.Last.Sessions.Select(session => session.Name));
        Assert.Equal("Sway", harness.View.Last.SelectedSession);
        Assert.Equal(2, harness.Sessions.Reads);
    }

    [Fact]
    public async Task A_correct_password_starts_the_session_and_asks_to_close()
    {
        var harness = NewHarness(SecretPrompt, Accepted, Accepted);
        var started = false;
        harness.Presenter.SessionStarted += () => started = true;
        await harness.Presenter.InitializeAsync();
        harness.View.Password = "secret-value";

        harness.View.Submit();
        await WaitUntilAsync(() => started);

        Assert.Equal(
        [
            """{"type":"create_session","username":"alice"}""",
            """{"type":"post_auth_message_response","response":"secret-value"}""",
            """{"type":"start_session","cmd":["sway"],"env":["XDG_CURRENT_DESKTOP=Sway","XDG_SESSION_DESKTOP=sway","XDG_SESSION_TYPE=wayland"]}""",
        ], harness.Channel.Written);
        Assert.Equal("Sway", harness.LastSessions.Read("alice").Value);
        Assert.Null(harness.View.Last.Banner);
        Assert.True(harness.View.ClearCount > 0);
        Assert.Equal(string.Empty, harness.View.Password);
        Assert.Equal(1, harness.View.FadeCount);
    }

    [Fact]
    public async Task A_keystroke_clears_the_banner()
    {
        var harness = NewHarness(SecretPrompt, Rejected);
        await harness.Presenter.InitializeAsync();
        harness.View.Password = "wrong";
        harness.View.Submit();
        await WaitUntilAsync(() => harness.View.Last.Banner is not null);

        harness.View.Type();
        await WaitUntilAsync(() => harness.View.Last.Banner is null);

        Assert.Null(harness.View.Last.Banner);
    }

    [Fact]
    public async Task A_rejected_password_shows_the_banner_clears_the_field_and_keeps_running()
    {
        var harness = NewHarness(SecretPrompt, Rejected);
        var started = false;
        harness.Presenter.SessionStarted += () => started = true;
        await harness.Presenter.InitializeAsync();
        harness.View.Password = "wrong";

        harness.View.Submit();
        await WaitUntilAsync(() => harness.View.Last.Banner is not null);

        Assert.Equal("Authentication failed. Try again.", harness.View.Last.Banner);
        Assert.True(harness.View.ClearCount > 0);
        Assert.True(harness.View.FocusCount > 0);
        Assert.False(started);
        Assert.False(harness.View.Busy);
        Assert.DoesNotContain(harness.View.Snapshots, snapshot => snapshot.Busy && snapshot.Banner is not null);
    }

    [Fact]
    public async Task A_pam_notice_reaches_the_banner()
    {
        var harness = NewHarness(
            """{"type":"auth_message","auth_message_type":"error","auth_message":"Account locked due to 3 failed logins"}""",
            Rejected);
        await harness.Presenter.InitializeAsync();
        harness.View.Password = "secret-value";

        harness.View.Submit();
        await WaitUntilAsync(() => harness.View.Last.Banner is not null);

        Assert.Equal("Account locked due to 3 failed logins", harness.View.Last.Banner);
    }

    [Fact]
    public async Task An_unreachable_service_is_named_in_the_banner()
    {
        var harness = NewHarness(connectError: new CoreError(GreetdErrorCodes.ConnectFailed, "no socket"));
        await harness.Presenter.InitializeAsync();
        harness.View.Password = "secret-value";

        harness.View.Submit();
        await WaitUntilAsync(() => harness.View.Last.Banner is not null);

        Assert.Equal("The authentication service is unreachable.", harness.View.Last.Banner);
    }

    [Fact]
    public async Task An_empty_password_is_refused_without_spending_a_pam_attempt()
    {
        var harness = NewHarness(SecretPrompt);
        await harness.Presenter.InitializeAsync();

        harness.View.Submit();
        await WaitUntilAsync(() => harness.View.Last.Banner is not null);

        Assert.Equal("Enter the password.", harness.View.Last.Banner);
        Assert.Empty(harness.Channel.Written);
        Assert.True(harness.View.FocusCount > 0);
    }

    [Fact]
    public async Task A_second_selection_is_ignored_while_an_authentication_runs()
    {
        var harness = NewHarness(slowFirstRead: true, SecretPrompt, Accepted, Accepted);
        await harness.Presenter.InitializeAsync();
        harness.View.Password = "secret-value";

        harness.View.Submit();
        harness.View.ChooseUser("bob");
        await WaitUntilAsync(() => harness.Channel.Written.Count >= 3);
        await Task.Delay(100);

        Assert.DoesNotContain(harness.View.Snapshots, snapshot => snapshot.SelectedUser == "bob");
    }

    [Fact]
    public async Task A_deactivated_presenter_can_authenticate_again_after_reactivation()
    {
        var harness = NewHarness(SecretPrompt, Accepted, Accepted);
        var started = false;
        harness.Presenter.SessionStarted += () => started = true;
        await harness.Presenter.InitializeAsync();
        await harness.Presenter.ActivateAsync();
        await harness.Presenter.DeactivateAsync();
        await harness.Presenter.ActivateAsync();
        harness.View.Password = "secret-value";

        harness.View.Submit();
        await WaitUntilAsync(() => started);

        Assert.True(started);
    }

    [Fact]
    public async Task A_resume_clears_the_stale_field_before_a_queued_submit()
    {
        var harness = NewHarness();
        await harness.Presenter.InitializeAsync();
        harness.View.Password = "stale-value";

        await harness.Presenter.ResumeAsync();

        Assert.Equal(string.Empty, harness.View.Password);
        Assert.True(harness.View.ClearCount > 0);

        harness.View.Submit();
        await WaitUntilAsync(() => harness.View.Errors.Exists(error => error.Code == PresenterErrorCodes.PasswordRequired));

        Assert.Empty(harness.Channel.Written);
    }

    [Fact]
    public async Task A_throwing_session_subscriber_does_not_fail_a_started_session()
    {
        var harness = NewHarness(SecretPrompt, Accepted, Accepted);
        harness.Presenter.SessionStarted += () => throw new InvalidOperationException("boom");
        await harness.Presenter.InitializeAsync();
        harness.View.Password = "secret-value";

        harness.View.Submit();
        await WaitUntilAsync(() => harness.View.Password.Length == 0 && !harness.View.Busy);

        Assert.Null(harness.View.Last.Banner);
        Assert.Equal(string.Empty, harness.View.Password);
    }

    [Fact]
    public async Task The_authenticate_command_runs_the_same_flow_as_the_password_field()
    {
        var harness = NewHarness(SecretPrompt, Accepted, Accepted);
        var started = false;
        harness.Presenter.SessionStarted += () => started = true;
        await harness.Presenter.InitializeAsync();
        harness.View.Password = "secret-value";

        harness.View.Invoke(GreeterCommandIds.Authenticate);
        await WaitUntilAsync(() => started);

        Assert.True(started);
    }

    [Fact]
    public async Task A_second_submit_while_busy_is_ignored()
    {
        var harness = NewHarness(slowFirstRead: true, SecretPrompt, Accepted, Accepted);
        await harness.Presenter.InitializeAsync();
        harness.View.Password = "secret-value";

        harness.View.Submit();
        harness.View.Submit();
        await WaitUntilAsync(() => harness.Channel.Written.Count >= 3);
        await Task.Delay(100);

        Assert.Equal(
            """{"type":"create_session","username":"alice"}""",
            harness.Channel.Written[0]);
        Assert.Single(harness.Channel.Written, line => line.Contains("create_session", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_clock_date_status_and_battery_are_formatted_once()
    {
        var harness = NewHarness();
        await harness.Presenter.InitializeAsync();

        await harness.Presenter.RefreshStatusAsync();
        await harness.Presenter.TickAsync();

        Assert.Equal("09:05", harness.View.Last.Clock);
        Assert.Equal("Saturday 12 December 2026", harness.View.Last.Date);
        Assert.Equal("Battery 82 % · discharging", harness.View.Last.BatteryLine);
        Assert.False(harness.View.Last.ShowNetwork);
        Assert.Null(harness.View.Last.BrightnessPercent);
        Assert.Null(harness.View.Last.AudioPercent);
    }

    [Fact]
    public async Task A_host_with_no_battery_shows_no_battery_line()
    {
        var harness = NewHarness(battery: null);
        await harness.Presenter.InitializeAsync();

        await harness.Presenter.TickAsync();

        Assert.Null(harness.View.Last.BatteryLine);
    }

    [Fact]
    public async Task Activation_renders_again_on_the_next_tick()
    {
        var harness = NewHarness();
        await harness.Presenter.InitializeAsync();
        await harness.Presenter.ActivateAsync();
        var renders = harness.View.Snapshots.Count;

        harness.Delay.Open();
        await WaitUntilAsync(() => harness.View.Snapshots.Count > renders);
        await harness.Presenter.DeactivateAsync();

        Assert.True(harness.View.Snapshots.Count > renders);
    }

    [Fact]
    public async Task A_resume_resets_the_handover_curtain_before_showing_the_greeter()
    {
        var harness = NewHarness();
        await harness.Presenter.InitializeAsync();

        await harness.Presenter.ResumeAsync();

        Assert.Equal(1, harness.View.ResetHandoverCount);
    }

    [Fact]
    public async Task A_deleted_account_leaves_the_list_when_the_session_closes()
    {
        var harness = NewHarness();
        harness.LastSessions.Write("bob", "GNOME");
        await harness.Presenter.InitializeAsync();
        harness.Users.SetUsers(new GreeterUser("bob", 1001, "Bob"));

        await harness.Presenter.ResumeAsync();

        Assert.Equal(["bob"], harness.View.Last.Users.Select(user => user.Name));
        Assert.Equal("bob", harness.View.Last.SelectedUser);
        Assert.Equal("GNOME", harness.View.Last.SelectedSession);
        Assert.Equal(2, harness.Users.Reads);
    }

    [Fact]
    public async Task A_changed_account_is_refreshed_when_the_session_closes()
    {
        var harness = NewHarness();
        await harness.Presenter.InitializeAsync();
        harness.Users.SetUsers(
            new GreeterUser("alice", 1000, "Alice Renamed"),
            new GreeterUser("bob", 1001, "Bob"));

        await harness.Presenter.ResumeAsync();

        Assert.Equal(["Alice Renamed", "Bob"], harness.View.Last.Users.Select(user => user.DisplayName));
        Assert.Equal("alice", harness.View.Last.SelectedUser);
        Assert.Equal(2, harness.Users.Reads);
    }

    [Fact]
    public async Task A_disposed_presenter_ignores_the_view()
    {
        var harness = NewHarness(SecretPrompt, Accepted, Accepted);
        await harness.Presenter.InitializeAsync();
        var renders = harness.View.Snapshots.Count;

        await harness.Presenter.DisposeAsync();
        harness.View.Password = "secret-value";
        harness.View.Submit();
        await Task.Delay(50);

        Assert.Equal(renders, harness.View.Snapshots.Count);
        Assert.Empty(harness.Channel.Written);
    }

    [Fact]
    public async Task Asking_for_a_restart_clears_a_typed_password_and_never_authenticates()
    {
        var harness = NewHarness(SecretPrompt, Accepted, Accepted);
        var started = false;
        harness.Presenter.SessionStarted += () => started = true;
        await harness.Presenter.InitializeAsync();
        harness.View.Password = "typed-secret";

        harness.View.Invoke(GreeterCommandIds.Reboot);
        await WaitUntilAsync(() => harness.Power.Reboots == 1);

        Assert.Equal(string.Empty, harness.View.Password);
        Assert.False(started);
        Assert.DoesNotContain(harness.View.Snapshots, snapshot => snapshot.Confirmation is not null);
        Assert.DoesNotContain(harness.Channel.Written, frame => frame.Contains("create_session", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_restart_without_connected_users_runs_without_confirmation()
    {
        var harness = NewHarness();
        await harness.Presenter.InitializeAsync();

        harness.View.Invoke(GreeterCommandIds.Reboot);
        await WaitUntilAsync(() => harness.Power.Reboots == 1);

        Assert.Equal(1, harness.Presence.Reads);
        Assert.DoesNotContain(harness.View.Snapshots, snapshot => snapshot.Confirmation is not null);
        Assert.Equal(0, harness.Power.PowerOffs);
    }

    [Fact]
    public async Task A_restart_asks_for_confirmation_when_another_user_is_connected()
    {
        var harness = new HarnessBuilder([], slowFirstRead: false)
        {
            Presence = new FakeUserSessionPresence { Connected = true },
        }.Build();
        await harness.Presenter.InitializeAsync();

        harness.View.Invoke(GreeterCommandIds.Reboot);
        await WaitUntilAsync(() => harness.View.Last.Confirmation is not null);

        Assert.Equal("Other users are connected. Restart the machine?", harness.View.Last.Confirmation);
        Assert.Equal(0, harness.Power.Reboots);

        harness.View.Invoke(GreeterCommandIds.Confirm);
        await WaitUntilAsync(() => harness.Power.Reboots == 1);

        Assert.Null(harness.View.Last.Confirmation);
    }

    [Fact]
    public async Task A_shutdown_asks_for_confirmation_when_another_user_is_connected()
    {
        var harness = new HarnessBuilder([], slowFirstRead: false)
        {
            Presence = new FakeUserSessionPresence { Connected = true },
        }.Build();
        await harness.Presenter.InitializeAsync();

        harness.View.Invoke(GreeterCommandIds.PowerOff);
        await WaitUntilAsync(() => harness.View.Last.Confirmation is not null);
        harness.View.Invoke(GreeterCommandIds.Confirm);
        await WaitUntilAsync(() => harness.Power.PowerOffs == 1);

        Assert.Equal("Other users are connected. Shut down the machine?", harness.View.Snapshots.First(s => s.Confirmation is not null).Confirmation);
        Assert.Equal("Shut down now", harness.View.Snapshots.First(s => s.Confirmation is not null).ConfirmLabel);
        Assert.Equal(0, harness.Power.Reboots);
    }

    [Fact]
    public async Task Repeated_power_commands_during_a_presence_lookup_run_once()
    {
        var presence = new FakeUserSessionPresence { Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
        var harness = new HarnessBuilder([], slowFirstRead: false) { Presence = presence }.Build();
        await harness.Presenter.InitializeAsync();
        harness.View.Invoke(GreeterCommandIds.Reboot);
        await WaitUntilAsync(() => presence.InFlight == 1);

        harness.View.Invoke(GreeterCommandIds.PowerOff);
        harness.View.Invoke(GreeterCommandIds.Reboot);
        presence.Hold.SetResult();
        await WaitUntilAsync(() => harness.Power.Reboots == 1);

        Assert.Equal(1, presence.Reads);
        Assert.Equal(1, presence.MaxInFlight);
        Assert.Equal(1, harness.Power.Reboots);
        Assert.Equal(0, harness.Power.PowerOffs);
        Assert.DoesNotContain(harness.View.Snapshots, snapshot => snapshot.Confirmation is not null);
    }

    [Fact]
    public async Task Deactivation_during_a_presence_lookup_does_not_show_a_confirmation()
    {
        var presence = new FakeUserSessionPresence
        {
            Connected = true,
            Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously),
        };
        var harness = new HarnessBuilder([], slowFirstRead: false) { Presence = presence }.Build();
        await harness.Presenter.InitializeAsync();
        await harness.Presenter.ActivateAsync();
        harness.View.Invoke(GreeterCommandIds.Reboot);
        await WaitUntilAsync(() => presence.InFlight == 1);

        await harness.Presenter.DeactivateAsync();

        Assert.Null(harness.View.Last.Confirmation);
        Assert.Equal(0, harness.Power.Reboots);
        Assert.Equal(0, harness.Power.PowerOffs);
        presence.Hold = null;
        presence.Connected = false;
        await harness.Presenter.ActivateAsync();
        harness.View.Invoke(GreeterCommandIds.Reboot);
        await WaitUntilAsync(() => harness.Power.Reboots == 1);
    }

    [Fact]
    public async Task A_session_presence_failure_falls_back_to_confirmation()
    {
        var harness = new HarnessBuilder([], slowFirstRead: false)
        {
            Presence = new FakeUserSessionPresence
            {
                Failure = new CoreError(SessionErrorCodes.Unreadable, "presence unavailable"),
            },
        }.Build();
        await harness.Presenter.InitializeAsync();

        harness.View.Invoke(GreeterCommandIds.Reboot);
        await WaitUntilAsync(() => harness.View.Last.Confirmation is not null);

        Assert.Equal("Restart the machine?", harness.View.Last.Confirmation);
        Assert.Equal(0, harness.Power.Reboots);
        harness.View.Invoke(GreeterCommandIds.Confirm);
        await WaitUntilAsync(() => harness.Power.Reboots == 1);
    }

    [Fact]
    public async Task A_power_action_keeps_the_greeter_busy_until_logind_answers()
    {
        var harness = NewHarness();
        harness.Power.Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await harness.Presenter.InitializeAsync();
        harness.View.Invoke(GreeterCommandIds.PowerOff);
        await WaitUntilAsync(() => harness.Power.PowerOffs == 1);

        Assert.True(harness.View.Busy);
        Assert.True(harness.View.Last.Busy);
        harness.Power.Hold.SetResult();
        await WaitUntilAsync(() => !harness.View.Busy);

        Assert.False(harness.View.Last.Busy);
    }

    [Fact]
    public async Task A_cancelled_restart_never_reaches_logind()
    {
        var harness = new HarnessBuilder([], slowFirstRead: false)
        {
            Presence = new FakeUserSessionPresence { Connected = true },
        }.Build();
        await harness.Presenter.InitializeAsync();

        harness.View.Invoke(GreeterCommandIds.Reboot);
        await WaitUntilAsync(() => harness.View.Last.Confirmation is not null);
        harness.View.Invoke(GreeterCommandIds.Cancel);
        await WaitUntilAsync(() => harness.View.Last.Confirmation is null);

        Assert.Equal(0, harness.Power.Reboots);
        Assert.Equal(0, harness.Power.PowerOffs);
    }

    [Fact]
    public async Task A_refused_power_action_is_named_in_the_banner()
    {
        var harness = NewHarness();
        harness.Power.Outcome = Result<bool>.Failure(
            new CoreError(PowerErrorCodes.Refused, "logind refused Reboot"));

        await harness.Presenter.InitializeAsync();
        harness.View.Invoke(GreeterCommandIds.PowerOff);
        await WaitUntilAsync(() => harness.View.Last.Banner is not null);

        Assert.Equal("The machine refused the request.", harness.View.Last.Banner);
    }

    [Fact]
    public void The_session_environment_names_the_desktop_and_the_session_type()
    {
        var wayland = new GreeterSession("GNOME", ["gnome-session"], GreeterSessionKind.Wayland, "gnome.desktop", "GNOME");
        var x11 = new GreeterSession("XFCE", ["xfce4-session"], GreeterSessionKind.X11, "xfce.desktop", "XFCE");

        Assert.Equal(["XDG_CURRENT_DESKTOP=GNOME", "XDG_SESSION_DESKTOP=gnome", "XDG_SESSION_TYPE=wayland"], GreeterPresenter.SessionEnvironment(wayland));
        Assert.Equal(["XDG_CURRENT_DESKTOP=XFCE", "XDG_SESSION_DESKTOP=xfce", "XDG_SESSION_TYPE=x11"], GreeterPresenter.SessionEnvironment(x11));
    }

    [Fact]
    public void A_session_without_a_desktop_name_still_carries_its_type()
    {
        var session = new GreeterSession("Bare", ["bare"], GreeterSessionKind.Wayland, "bare.desktop", string.Empty);

        Assert.Equal(["XDG_SESSION_DESKTOP=bare", "XDG_SESSION_TYPE=wayland"], GreeterPresenter.SessionEnvironment(session));
    }

    [Fact]
    public void The_session_desktop_id_comes_from_the_desktop_file()
    {
        var session = new GreeterSession(
            "KDE Plasma",
            ["startplasma-wayland"],
            GreeterSessionKind.Wayland,
            "/usr/share/wayland-sessions/plasma.desktop",
            "KDE");

        Assert.Contains("XDG_SESSION_DESKTOP=plasma", GreeterPresenter.SessionEnvironment(session));
    }

    [Fact]
    public async Task The_status_reads_quick_controls_and_network()
    {
        var controls = new FakeQuickControl(new QuickStatus(75, 64));
        var network = new FakeNetworkStatusReader(new NetworkStatus(NetworkConnectionKind.Wireless, "wlo1", "CafeWiFi"));
        var harness = new HarnessBuilder([], slowFirstRead: false) { Controls = controls, Network = network }.Build();

        await harness.Presenter.InitializeAsync();

        Assert.Equal(75, harness.View.Last.BrightnessPercent);
        Assert.Equal(64, harness.View.Last.AudioPercent);
        Assert.True(harness.View.Last.ShowNetwork);
        Assert.True(harness.View.Last.NetworkIsWireless);
        Assert.Equal("Wi-Fi · CafeWiFi", harness.View.Last.NetworkLine);
    }

    [Fact]
    public async Task Brightness_and_audio_changes_go_through_the_control_service()
    {
        var controls = new FakeQuickControl(new QuickStatus(50, 30));
        var harness = new HarnessBuilder([], slowFirstRead: false) { Controls = controls }.Build();
        await harness.Presenter.InitializeAsync();

        harness.View.ChangeBrightness(80);
        await WaitUntilAsync(() => harness.View.Last.BrightnessPercent == 80);
        harness.View.ChangeAudio(25);
        await WaitUntilAsync(() => harness.View.Last.AudioPercent == 25);

        Assert.Equal([80], controls.BrightnessSets);
        Assert.Equal([25], controls.AudioSets);
        Assert.Equal(80, harness.View.Last.BrightnessPercent);
        Assert.Equal(25, harness.View.Last.AudioPercent);
    }

    [Fact]
    public async Task Quick_control_events_before_the_initial_load_are_ignored()
    {
        var controls = new FakeQuickControl(new QuickStatus(50, 30));
        var harness = new HarnessBuilder([], slowFirstRead: false) { Controls = controls }.Build();

        harness.View.ChangeBrightness(90);
        harness.View.ChangeAudio(10);
        await Task.Delay(50);

        Assert.Empty(controls.BrightnessSets);
        Assert.Empty(controls.AudioSets);

        await harness.Presenter.InitializeAsync();
        harness.View.ChangeBrightness(90);
        await WaitUntilAsync(() => harness.View.Last.BrightnessPercent == 90);
        Assert.Equal([90], controls.BrightnessSets);
    }

    [Fact]
    public async Task Rapid_slider_changes_coalesce_to_one_in_flight_request()
    {
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var controls = new FakeQuickControl(new QuickStatus(0, 0)) { Hold = hold };
        var harness = new HarnessBuilder([], slowFirstRead: false) { Controls = controls }.Build();
        await harness.Presenter.InitializeAsync();

        harness.View.ChangeBrightness(1);
        await WaitUntilAsync(() => controls.InFlight == 1);
        for (var value = 2; value <= 50; value++)
        {
            harness.View.ChangeBrightness(value);
        }

        Assert.Equal(1, controls.InFlight);
        Assert.Equal(1, controls.MaxInFlight);
        hold.SetResult();
        await WaitUntilAsync(() => harness.View.Last.BrightnessPercent == 50);

        Assert.Equal(1, controls.MaxInFlight);
        Assert.True(controls.BrightnessSets.Count <= 2, $"the drag sent {controls.BrightnessSets.Count} requests");
        Assert.Equal(50, controls.BrightnessSets[^1]);
    }

    [Fact]
    public async Task Brightness_requests_below_five_percent_are_clamped()
    {
        var controls = new FakeQuickControl(new QuickStatus(50, 30));
        var harness = new HarnessBuilder([], slowFirstRead: false) { Controls = controls }.Build();
        await harness.Presenter.InitializeAsync();

        harness.View.ChangeBrightness(0);
        await WaitUntilAsync(() => harness.View.Last.BrightnessPercent == 5);

        Assert.Equal([5], controls.BrightnessSets);
        harness.View.ChangeAudio(0);
        await WaitUntilAsync(() => harness.View.Last.AudioPercent == 0);
        Assert.Equal([0], controls.AudioSets);
    }

    [Fact]
    public async Task Interleaved_brightness_and_audio_changes_keep_the_latest_of_each()
    {
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var controls = new FakeQuickControl(new QuickStatus(10, 10)) { Hold = hold };
        var harness = new HarnessBuilder([], slowFirstRead: false) { Controls = controls }.Build();
        await harness.Presenter.InitializeAsync();

        harness.View.ChangeBrightness(20);
        await WaitUntilAsync(() => controls.InFlight == 1);
        harness.View.ChangeAudio(30);
        harness.View.ChangeBrightness(40);
        harness.View.ChangeAudio(50);
        hold.SetResult();
        await WaitUntilAsync(() => harness.View.Last.BrightnessPercent == 40 && harness.View.Last.AudioPercent == 50);

        Assert.Equal(1, controls.MaxInFlight);
        Assert.Equal([20, 40], controls.BrightnessSets);
        Assert.Equal([50], controls.AudioSets);
    }

    [Fact]
    public async Task Deactivation_cancels_pending_control_work_without_a_banner()
    {
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var controls = new FakeQuickControl(new QuickStatus(10, 10)) { Hold = hold };
        var harness = new HarnessBuilder([], slowFirstRead: false) { Controls = controls }.Build();
        await harness.Presenter.InitializeAsync();
        await harness.Presenter.ActivateAsync();
        harness.View.ChangeBrightness(20);
        await WaitUntilAsync(() => controls.InFlight == 1);
        harness.View.ChangeAudio(30);
        harness.View.ChangeBrightness(40);

        await harness.Presenter.DeactivateAsync();
        controls.Hold = null;
        await harness.Presenter.ActivateAsync();
        harness.View.ChangeBrightness(60);
        await WaitUntilAsync(() => harness.View.Last.BrightnessPercent == 60);

        Assert.Null(harness.View.Last.Banner);
        Assert.Equal([60], controls.BrightnessSets);
        Assert.Empty(controls.AudioSets);
    }

    [Fact]
    public async Task A_control_exception_clears_pending_values_and_the_next_change_works()
    {
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var controls = new FakeQuickControl(new QuickStatus(10, 10))
        {
            Hold = hold,
            Throw = new InvalidOperationException("boom"),
        };
        var harness = new HarnessBuilder([], slowFirstRead: false) { Controls = controls }.Build();
        await harness.Presenter.InitializeAsync();
        harness.View.ChangeBrightness(20);
        await WaitUntilAsync(() => controls.InFlight == 1);
        harness.View.ChangeAudio(30);
        harness.View.ChangeBrightness(40);
        hold.SetResult();
        await WaitUntilAsync(() => harness.Reports.Count == 1);

        controls.Throw = null;
        controls.Hold = null;
        harness.View.ChangeBrightness(60);
        await WaitUntilAsync(() => harness.View.Last.BrightnessPercent == 60);

        Assert.Equal([60], controls.BrightnessSets);
        Assert.Empty(controls.AudioSets);
    }

    [Fact]
    public async Task A_network_change_event_refreshes_the_glyph_immediately()
    {
        var network = new FakeNetworkStatusReader(NetworkStatus.None);
        var events = new FakeNetworkChangeSource();
        var harness = new HarnessBuilder([], slowFirstRead: false)
        {
            Network = network,
            NetworkEvents = events,
        }.Build();
        await harness.Presenter.InitializeAsync();
        await harness.Presenter.ActivateAsync();
        await WaitUntilAsync(() => events.Waits >= 1);
        Assert.False(harness.View.Last.ShowNetwork);

        network.Status = new NetworkStatus(NetworkConnectionKind.Wireless, "wlo1", "CafeWiFi");
        events.Trigger();
        await WaitUntilAsync(() => harness.View.Last.ShowNetwork);

        Assert.Equal("Wi-Fi · CafeWiFi", harness.View.Last.NetworkLine);
        Assert.True(network.Reads > 1);
        await harness.Presenter.DeactivateAsync();
    }

    [Fact]
    public async Task Each_status_refresh_reads_the_control_service_and_network_once()
    {
        var controls = new FakeQuickControl(new QuickStatus(40, 30));
        var network = new FakeNetworkStatusReader(new NetworkStatus(NetworkConnectionKind.Wired, "enp4s0"));
        var harness = new HarnessBuilder([], slowFirstRead: false) { Controls = controls, Network = network }.Build();

        await harness.Presenter.InitializeAsync();
        Assert.Equal(1, controls.Reads);
        Assert.Equal(1, network.Reads);

        await harness.Presenter.RefreshStatusAsync();
        Assert.Equal(2, controls.Reads);
        Assert.Equal(2, network.Reads);

        await harness.Presenter.ResumeAsync();
        Assert.Equal(3, controls.Reads);
        Assert.Equal(3, network.Reads);
    }

    [Fact]
    public async Task A_failed_control_read_hides_brightness_and_audio_without_a_banner()
    {
        var controls = new FakeQuickControl(new QuickStatus(40, 30))
        {
            ReadFailure = new CoreError(ControlErrorCodes.Unavailable, "controls unavailable"),
        };
        var harness = new HarnessBuilder([], slowFirstRead: false) { Controls = controls }.Build();

        await harness.Presenter.InitializeAsync();

        Assert.Null(harness.View.Last.BrightnessPercent);
        Assert.Null(harness.View.Last.AudioPercent);
        Assert.False(harness.View.Last.ShowBrightness);
        Assert.False(harness.View.Last.ShowAudio);
        Assert.Null(harness.View.Last.Banner);
    }

    [Fact]
    public async Task Quick_control_changes_are_ignored_while_a_power_action_is_busy()
    {
        var controls = new FakeQuickControl(new QuickStatus(50, 50));
        var harness = new HarnessBuilder([], slowFirstRead: false) { Controls = controls }.Build();
        harness.Power.Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await harness.Presenter.InitializeAsync();
        harness.View.Invoke(GreeterCommandIds.PowerOff);
        await WaitUntilAsync(() => harness.Power.PowerOffs == 1);

        harness.View.ChangeBrightness(90);
        harness.View.ChangeAudio(90);

        Assert.Empty(controls.BrightnessSets);
        Assert.Empty(controls.AudioSets);
        harness.Power.Hold.SetResult();
        await WaitUntilAsync(() => !harness.View.Busy);
        Assert.Empty(controls.BrightnessSets);
        Assert.Empty(controls.AudioSets);
    }

    [Fact]
    public async Task A_failed_audio_control_keeps_the_typed_password()
    {
        var controls = new FakeQuickControl(new QuickStatus(50, 30))
        {
            Failure = new CoreError(ControlErrorCodes.Failed, "audio refused"),
        };
        var harness = new HarnessBuilder([], slowFirstRead: false) { Controls = controls }.Build();
        await harness.Presenter.InitializeAsync();
        harness.View.Password = "typed";
        var clears = harness.View.ClearCount;
        var focuses = harness.View.FocusCount;

        harness.View.ChangeAudio(20);
        await WaitUntilAsync(() => harness.View.Last.Banner is not null);

        Assert.Equal("audio refused", harness.View.Last.Banner);
        Assert.Equal("typed", harness.View.Password);
        Assert.Equal(clears, harness.View.ClearCount);
        Assert.Equal(focuses, harness.View.FocusCount);
    }

    [Fact]
    public async Task A_failed_quick_control_shows_the_banner()
    {
        var controls = new FakeQuickControl(new QuickStatus(50, 30))
        {
            Failure = new CoreError(ControlErrorCodes.Failed, "brightness refused"),
        };
        var harness = new HarnessBuilder([], slowFirstRead: false) { Controls = controls }.Build();
        await harness.Presenter.InitializeAsync();
        harness.View.Password = "typed-password";
        var clears = harness.View.ClearCount;
        var focuses = harness.View.FocusCount;

        harness.View.ChangeBrightness(10);
        await WaitUntilAsync(() => harness.View.Last.Banner is not null);

        Assert.Equal("brightness refused", harness.View.Last.Banner);
        Assert.Equal("typed-password", harness.View.Password);
        Assert.Equal(clears, harness.View.ClearCount);
        Assert.Equal(focuses, harness.View.FocusCount);
    }

    [Theory]
    [InlineData(BatteryState.Charging, 55, "Battery 55 % · charging")]
    [InlineData(BatteryState.Full, 100, "Battery 100 % · charging")]
    [InlineData(BatteryState.PendingCharge, 80, "Battery 80 % · charging")]
    [InlineData(BatteryState.Discharging, 42, "Battery 42 % · discharging")]
    [InlineData(BatteryState.PendingDischarge, 41, "Battery 41 % · discharging")]
    [InlineData(BatteryState.Empty, 0, "Battery 0 % · empty")]
    [InlineData(BatteryState.Unknown, 50, null)]
    public void The_battery_line_names_the_state(BatteryState state, double percentage, string? expected)
    {
        Assert.Equal(expected, GreeterPresenter.DescribeBattery(new BatteryStatus(state, percentage)));
    }

    [Fact]
    public void A_status_without_any_reading_is_not_a_line()
    {
        Assert.Null(GreeterPresenter.DescribeBattery(null));
        Assert.Equal("Battery 80 % · charging", GreeterPresenter.DescribeBattery(new BatteryStatus(BatteryState.PendingCharge, 80)));
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("the greeter did not reach the expected state");
            }

            await Task.Delay(10);
        }
    }

    private static Harness NewHarness(params string[] replies) => new HarnessBuilder(replies, slowFirstRead: false).Build();

    private static Harness NewHarness(bool slowFirstRead, params string[] replies) => new HarnessBuilder(replies, slowFirstRead).Build();

    private static Harness NewHarness(CoreError connectError) => new HarnessBuilder(connectError).Build();

    private static Harness NewHarness(BatteryStatus? battery) => new HarnessBuilder(battery).Build();

    private sealed class HarnessBuilder
    {
        private readonly string[] _replies;
        private readonly bool _slowFirstRead;
        private readonly CoreError? _connectError;
        private readonly BatteryStatus? _battery;
        private readonly bool _hasBattery;

        internal IQuickControl Controls { get; set; } = UnavailableQuickControl.Instance;

        internal INetworkStatusReader Network { get; set; } = NoNetworkStatusReader.Instance;

        internal IUserSessionPresence Presence { get; set; } = new FakeUserSessionPresence();

        internal INetworkChangeSource NetworkEvents { get; set; } = NoNetworkChangeSource.Instance;

        internal List<Exception> Reports { get; } = [];

        internal HarnessBuilder(string[] replies, bool slowFirstRead)
        {
            _replies = replies;
            _slowFirstRead = slowFirstRead;
            _battery = new BatteryStatus(BatteryState.Discharging, 82);
            _hasBattery = true;
        }

        internal HarnessBuilder(CoreError connectError)
        {
            _replies = [];
            _connectError = connectError;
        }

        internal HarnessBuilder(BatteryStatus? battery)
        {
            _replies = [];
            _battery = battery;
            _hasBattery = true;
        }

        internal Harness Build()
        {
            var view = new FakeGreeterView();
            var channel = new RecordingChannel(_replies, _slowFirstRead);
            var lastSessions = new FakeLastSessions();
            var power = new FakePowerService();
            var sessions = new FakeSessionDirectory(
            [
                new GreeterSession("Sway", ["sway"], GreeterSessionKind.Wayland, "sway.desktop", "Sway"),
                new GreeterSession("GNOME", ["gnome-session"], GreeterSessionKind.Wayland, "gnome.desktop", "GNOME"),
            ]);
            var delay = new GatedDelay();
            var users = new FakeUserDirectory([new GreeterUser("alice", 1000, "Alice"), new GreeterUser("bob", 1001, "Bob")]);
            var battery = _hasBattery
                ? _battery is null ? new BatteryStatus(BatteryState.Unknown, 0) : _battery
                : null;
            var options = new GreeterPresenterOptions
            {
                Connect = _connectError is { } error
                    ? _ => ValueTask.FromResult(Result<GreetdClient>.Failure(error))
                    : _ => ValueTask.FromResult(Result<GreetdClient>.Success(GreetdClient.OverChannel(channel))),
                Users = users,
                Sessions = sessions,
                Status = new SystemStatusReader(
                    new FakeProcStatusSource(new SystemStatus(
                        TimeSpan.FromMinutes(125),
                        0.5,
                        0.4,
                        0.3,
                        4L * 1024 * 1024 * 1024,
                        16L * 1024 * 1024 * 1024,
                        null)),
                    new FakeBatteryReader(battery)),
                Controls = Controls,
                Network = Network,
                NetworkEvents = NetworkEvents,
                Presence = Presence,
                LastSessions = lastSessions,
                Power = power,
                Branding = new BrandingLoader("/srv/absent/branding.json"),
                Time = new FixedTimeProvider(Noon),
                Delay = delay.WaitAsync,
                Report = Reports.Add,
            };

            return new Harness(new GreeterPresenter(view, options), view, channel, lastSessions, delay, power, users, sessions, (FakeUserSessionPresence)Presence, Reports);
        }
    }

    private sealed record Harness(
        GreeterPresenter Presenter,
        FakeGreeterView View,
        RecordingChannel Channel,
        FakeLastSessions LastSessions,
        GatedDelay Delay,
        FakePowerService Power,
        FakeUserDirectory Users,
        FakeSessionDirectory Sessions,
        FakeUserSessionPresence Presence,
        List<Exception> Reports);

    private sealed class RecordingChannel : IGreetdChannel
    {
        private readonly Queue<string> _replies;
        private readonly bool _slowFirstRead;
        private int _reads;

        internal RecordingChannel(IEnumerable<string> replies, bool slowFirstRead)
        {
            _replies = new Queue<string>(replies);
            _slowFirstRead = slowFirstRead;
        }

        internal List<string> Written { get; } = [];

        public ValueTask<Result<int>> WriteAsync(ReadOnlyMemory<byte> frame, CancellationToken cancellationToken)
        {
            Written.Add(GreetdFrames.Payload(frame.Span));
            return ValueTask.FromResult(Result<int>.Success(frame.Length));
        }

        public async ValueTask<Result<byte[]>> ReadFrameAsync(CancellationToken cancellationToken)
        {
            _reads += 1;
            if (_slowFirstRead && _reads == 1)
            {
                await Task.Delay(150, cancellationToken).ConfigureAwait(false);
            }

            return _replies.Count == 0
                ? Result<byte[]>.Failure(new CoreError(GreetdErrorCodes.ReadFailed, "no reply left"))
                : Result<byte[]>.Success(GreetdFrames.Reply(_replies.Dequeue()));
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
