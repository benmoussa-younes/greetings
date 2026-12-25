// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using Core.Mvp.Presentation;
using Core.Mvp.Presenters;
using Core.Results;
using Greetings.App.Views;
using Greetings.Core.Adapters;
using Greetings.Core.Branding;
using Greetings.Core.Control;
using Greetings.Core.Greetd;
using Greetings.Core.Models;

namespace Greetings.App.Presenters;

public sealed record GreeterPresenterOptions
{
    public required Func<CancellationToken, ValueTask<Result<GreetdClient>>> Connect { get; init; }

    public required IUserDirectory Users { get; init; }

    public required ISessionDirectory Sessions { get; init; }

    public required SystemStatusReader Status { get; init; }

    public required ILastSessionStore LastSessions { get; init; }

    public required BrandingLoader Branding { get; init; }

    public required IPowerService Power { get; init; }

    public IQuickControl Controls { get; init; } = UnavailableQuickControl.Instance;

    public INetworkStatusReader Network { get; init; } = NoNetworkStatusReader.Instance;

    public IUserSessionPresence Presence { get; init; } = NoUserSessionPresence.Instance;

    public INetworkChangeSource NetworkEvents { get; init; } = NoNetworkChangeSource.Instance;

    public TimeProvider Time { get; init; } = TimeProvider.System;

    public TimeSpan StatusInterval { get; init; } = TimeSpan.FromSeconds(30);

    public Func<TimeSpan, CancellationToken, Task> Delay { get; init; } = Task.Delay;

    public int MaximumAnswers { get; init; } = 8;

    public TimeSpan ExchangeTimeout { get; init; } = TimeSpan.FromSeconds(60);

    public Action<Exception>? Report { get; init; }
}

public sealed class GreeterPresenter : PresenterBase<IGreeterView>
{
    private static readonly TimeSpan ShutdownBudget = TimeSpan.FromSeconds(2);

    private static readonly TimeSpan HandoverFade = TimeSpan.FromMilliseconds(160);

    private readonly GreeterPresenterOptions _options;
    private CancellationTokenSource _lifetime = new();
    private GreeterSnapshot _snapshot = GreeterSnapshot.Empty;
    private IReadOnlyList<GreeterSession> _sessions = [];
    private GreetdClient? _client;
    private GreeterPowerAction _pendingPower;
    private Task? _clock;
    private Task? _status;
    private Task? _networkWatch;
    private bool _busy;
    private int _disposed;

    private int _powerRequest;

    private int _loaded;

    private readonly object _levelGate = new();

    private int? _pendingBrightness;

    private int? _pendingAudio;

    private bool _levelPumpRunning;

    private Task? _levelPump;

    public GreeterPresenter(IGreeterView view, GreeterPresenterOptions options)
        : base(view)
    {
        ArgumentNullException.ThrowIfNull(options);

        _options = options;
        View.PasswordSubmitted += OnPasswordSubmitted;
        View.PasswordChanged += OnPasswordChanged;
        View.UserSelected += OnUserSelected;
        View.SessionSelected += OnSessionSelected;
        View.CommandInvoked += OnCommandInvoked;
        View.BrightnessChanged += OnBrightnessChanged;
        View.AudioChanged += OnAudioChanged;
    }

    public event Action? SessionStarted;

    public GreeterSnapshot Snapshot => _snapshot;

    protected override ValueTask OnInitializeAsync(CancellationToken cancellationToken) =>
        new(LoadAsync(cancellationToken));

    protected override ValueTask OnActivateAsync(CancellationToken cancellationToken)
    {
        if (_lifetime.IsCancellationRequested)
        {
            _lifetime.Dispose();
            _lifetime = new CancellationTokenSource();
        }

        _clock ??= RunClockAsync(_lifetime.Token);
        _status ??= RunStatusAsync(_lifetime.Token);
        _networkWatch ??= RunNetworkWatchAsync(_lifetime.Token);
        return ValueTask.CompletedTask;
    }

    protected override ValueTask OnDeactivateAsync(CancellationToken cancellationToken) =>
        StopAsync();

    protected override async ValueTask OnDisposeAsync()
    {
        Interlocked.Exchange(ref _disposed, 1);
        View.PasswordSubmitted -= OnPasswordSubmitted;
        View.PasswordChanged -= OnPasswordChanged;
        View.UserSelected -= OnUserSelected;
        View.SessionSelected -= OnSessionSelected;
        View.CommandInvoked -= OnCommandInvoked;
        View.BrightnessChanged -= OnBrightnessChanged;
        View.AudioChanged -= OnAudioChanged;
        View.ClearPassword();
        await StopAsync().ConfigureAwait(true);
        _lifetime.Dispose();
    }

    internal Task TickAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _snapshot = Stamp(_snapshot);
        Render();
        return Task.CompletedTask;
    }

    internal async Task ResumeAsync()
    {
        _busy = false;
        _snapshot = _snapshot with { Banner = null, Busy = false };
        View.ResetHandover();
        View.ClearPassword();
        Render();
        View.FocusPassword();
        await RefreshUsersAsync().ConfigureAwait(true);
        await RefreshSessionsAsync().ConfigureAwait(true);
        await RefreshStatusAsync().ConfigureAwait(true);
        Render();
    }

    internal async Task RefreshStatusAsync(CancellationToken cancellationToken = default)
    {
        var status = await Task.Run(async () => await _options.Status.ReadAsync(cancellationToken).ConfigureAwait(false), cancellationToken)
            .ConfigureAwait(true);
        var quick = await Task.Run(async () => await _options.Controls.ReadAsync(cancellationToken).ConfigureAwait(false), cancellationToken)
            .ConfigureAwait(true);
        var network = await Task.Run(_options.Network.Read, cancellationToken).ConfigureAwait(true);
        var controls = quick.ValueOr(QuickStatus.Unavailable);
        _snapshot = _snapshot with
        {
            BatteryLine = DescribeBattery(status.Battery),
            ShowNetwork = network.IsConnected,
            NetworkIsWireless = network.IsWireless,
            NetworkLine = network.Line,
            BrightnessPercent = controls.BrightnessPercent,
            AudioPercent = controls.AudioPercent,
        };
    }

    internal static string? DescribeBattery(BatteryStatus? battery)
    {
        if (battery is null || !battery.IsPresent)
        {
            return null;
        }

        var state = battery.State switch
        {
            BatteryState.Charging or BatteryState.Full or BatteryState.PendingCharge => "charging",
            BatteryState.Discharging or BatteryState.PendingDischarge => "discharging",
            BatteryState.Empty => "empty",
            _ => null,
        };
        return state is null
            ? string.Format(CultureInfo.InvariantCulture, "Battery {0} %", battery.WholePercentage)
            : string.Format(CultureInfo.InvariantCulture, "Battery {0} % · {1}", battery.WholePercentage, state);
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        var branding = await Task.Run(_options.Branding.Load, cancellationToken).ConfigureAwait(true);
        var users = await Task.Run(_options.Users.Read, cancellationToken).ConfigureAwait(true);
        var sessions = await Task.Run(_options.Sessions.Read, cancellationToken).ConfigureAwait(true);

        _sessions = sessions.ValueOr([]);
        var accounts = users.ValueOr([]);
        var selectedUser = accounts.Count == 0 ? null : accounts[0].Name;
        var remembered = selectedUser is null
            ? null
            : await Task.Run(() => LastSessionOf(selectedUser), cancellationToken).ConfigureAwait(true);

        _snapshot = _snapshot with
        {
            Title = branding.ValueOr(BrandingConfig.Default).Title,
            Users = accounts.Select(user => new GreeterUserItem(user.Name, user.DisplayName)).ToArray(),
            Sessions = _sessions.Select(session => new GreeterSessionItem(session.Name, session.Kind.ToString())).ToArray(),
            SelectedUser = selectedUser,
            SelectedSession = ResolveSession(remembered),
            Commands = new CommandSet([new AppCommand(GreeterCommandIds.Authenticate, "Sign in")]),
        };

        _snapshot = Stamp(_snapshot);
        Render();
        View.FocusPassword();
        await RefreshStatusAsync(cancellationToken).ConfigureAwait(true);
        Volatile.Write(ref _loaded, 1);
        Render();
    }

    private async Task RefreshUsersAsync(CancellationToken cancellationToken = default)
    {
        var users = await Task.Run(_options.Users.Read, cancellationToken).ConfigureAwait(true);
        if (users.TryGetError(out _))
        {
            return;
        }

        var accounts = users.Value;
        var selectedUser = accounts.Any(user => user.Name == _snapshot.SelectedUser)
            ? _snapshot.SelectedUser
            : accounts.Count == 0 ? null : accounts[0].Name;
        var remembered = selectedUser is null
            ? null
            : await Task.Run(() => LastSessionOf(selectedUser), cancellationToken).ConfigureAwait(true);

        _snapshot = _snapshot with
        {
            Users = accounts.Select(user => new GreeterUserItem(user.Name, user.DisplayName)).ToArray(),
            SelectedUser = selectedUser,
            SelectedSession = selectedUser == _snapshot.SelectedUser
                ? _snapshot.SelectedSession
                : ResolveSession(remembered),
        };
    }

    private async Task RefreshSessionsAsync(CancellationToken cancellationToken = default)
    {
        var sessions = await Task.Run(_options.Sessions.Read, cancellationToken).ConfigureAwait(true);
        if (sessions.TryGetError(out _))
        {
            return;
        }

        _sessions = sessions.Value;
        var remembered = _snapshot.SelectedUser is { } userName
            ? await Task.Run(() => LastSessionOf(userName), cancellationToken).ConfigureAwait(true)
            : null;
        var preferred = _sessions.Any(session => session.Name == _snapshot.SelectedSession)
            ? _snapshot.SelectedSession
            : remembered;

        _snapshot = _snapshot with
        {
            Sessions = _sessions.Select(session => new GreeterSessionItem(session.Name, session.Kind.ToString())).ToArray(),
            SelectedSession = ResolveSession(preferred),
        };
    }

    private TimeSpan UntilNextMinute()
    {
        var now = _options.Time.GetLocalNow();
        var next = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, now.Offset).AddMinutes(1);
        var delay = next - now;
        return delay > TimeSpan.Zero ? delay : TimeSpan.FromSeconds(1);
    }

    private GreeterSnapshot Stamp(GreeterSnapshot snapshot)
    {
        var now = _options.Time.GetLocalNow();
        return snapshot with
        {
            Clock = now.ToString("HH:mm", CultureInfo.InvariantCulture),
            Date = now.ToString("dddd d MMMM yyyy", CultureInfo.InvariantCulture),
        };
    }

    private string? ResolveSession(string? preferred)
    {
        if (_sessions.Count == 0)
        {
            return null;
        }

        return preferred is not null && _sessions.Any(session => session.Name == preferred)
            ? preferred
            : _sessions[0].Name;
    }

    private string? LastSessionOf(string userName)
    {
        var stored = _options.LastSessions.Read(userName);
        return stored.TryGetValue(out var session) && session.Length > 0 ? session : null;
    }

    private async Task RunClockAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await TickAsync(cancellationToken).ConfigureAwait(true);
                await _options.Delay(UntilNextMinute(), cancellationToken).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception)
            {
                _options.Report?.Invoke(exception);
            }
        }
    }

    private async Task RunStatusAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await _options.Delay(_options.StatusInterval, cancellationToken).ConfigureAwait(true);
                await RefreshStatusAsync(cancellationToken).ConfigureAwait(true);
                Render();
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception)
            {
                _options.Report?.Invoke(exception);
            }
        }
    }

    private async Task RunNetworkWatchAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await _options.NetworkEvents.WaitForChangeAsync(cancellationToken).ConfigureAwait(true);
                if (cancellationToken.IsCancellationRequested)
                {
                    return;
                }

                await RefreshStatusAsync(cancellationToken).ConfigureAwait(true);
                Render();
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception)
            {
                _options.Report?.Invoke(exception);
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken).ConfigureAwait(true);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    private async ValueTask StopAsync()
    {
        await _lifetime.CancelAsync().ConfigureAwait(true);
        Task? pump;
        lock (_levelGate)
        {
            _pendingBrightness = null;
            _pendingAudio = null;
            pump = _levelPump;
            _levelPump = null;
        }

        var clock = _clock;
        var status = _status;
        var networkWatch = _networkWatch;
        _clock = null;
        _status = null;
        _networkWatch = null;

        await SettleAsync(pump).ConfigureAwait(true);
        await SettleAsync(networkWatch).ConfigureAwait(true);
        await SettleAsync(clock).ConfigureAwait(true);
        await SettleAsync(status).ConfigureAwait(true);
        await CancelPendingAsync().ConfigureAwait(true);
    }

    private static async ValueTask SettleAsync(Task? loop)
    {
        if (loop is null)
        {
            return;
        }

        try
        {
            await loop.WaitAsync(ShutdownBudget).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is TimeoutException or OperationCanceledException)
        {
        }
    }

    private void OnPasswordSubmitted()
    {
        if (Volatile.Read(ref _disposed) != 0 || _busy)
        {
            return;
        }

        Dispatch(SubmitAsync);
    }

    private void OnPasswordChanged()
    {
        if (_snapshot.Banner is not null)
        {
            _snapshot = _snapshot with { Banner = null };
            Render();
        }
    }

    private void OnCommandInvoked(string command)
    {
        if (command == GreeterCommandIds.Authenticate)
        {
            OnPasswordSubmitted();
            return;
        }

        if (command == GreeterCommandIds.Reboot)
        {
            Dispatch(() => RequestPowerAsync(GreeterPowerAction.Reboot));
            return;
        }

        if (command == GreeterCommandIds.PowerOff)
        {
            Dispatch(() => RequestPowerAsync(GreeterPowerAction.PowerOff));
            return;
        }

        if (command == GreeterCommandIds.Confirm)
        {
            Dispatch(ConfirmPowerAsync);
            return;
        }

        if (command == GreeterCommandIds.Cancel)
        {
            _pendingPower = GreeterPowerAction.None;
            _snapshot = _snapshot with { Confirmation = null, ConfirmLabel = "Confirm" };
            Render();
            View.FocusPassword();
        }
    }

    private async Task RequestPowerAsync(GreeterPowerAction action)
    {
        if (_busy || action == GreeterPowerAction.None || Interlocked.Exchange(ref _powerRequest, 1) != 0)
        {
            return;
        }

        try
        {
            var presence = await _options.Presence.HasConnectedUsersAsync(_lifetime.Token).ConfigureAwait(true);
            if (_busy || Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            if (!presence.IsSuccess || presence.Value)
            {
                AskConfirmation(action, otherUsers: presence.IsSuccess && presence.Value);
                return;
            }

            await ExecutePowerAsync(action).ConfigureAwait(true);
        }
        finally
        {
            _ = Interlocked.Exchange(ref _powerRequest, 0);
        }
    }

    private void AskConfirmation(GreeterPowerAction action, bool otherUsers)
    {
        if (_busy)
        {
            return;
        }

        _pendingPower = action;
        View.ClearPassword();
        var restart = action == GreeterPowerAction.Reboot;
        var prefix = otherUsers ? "Other users are connected. " : string.Empty;
        _snapshot = _snapshot with
        {
            Confirmation = restart ? prefix + "Restart the machine?" : prefix + "Shut down the machine?",
            ConfirmLabel = restart ? "Restart now" : "Shut down now",
        };
        Render();
    }

    private async Task ConfirmPowerAsync()
    {
        var action = _pendingPower;
        _pendingPower = GreeterPowerAction.None;
        await ExecutePowerAsync(action).ConfigureAwait(true);
    }

    private async Task ExecutePowerAsync(GreeterPowerAction action)
    {
        _pendingPower = GreeterPowerAction.None;
        _snapshot = _snapshot with { Confirmation = null, ConfirmLabel = "Confirm" };
        Render();

        if (action == GreeterPowerAction.None || _busy)
        {
            return;
        }

        View.ClearPassword();
        _busy = true;
        View.SetBusy(true);
        _snapshot = _snapshot with { Busy = true };
        Render();
        var outcome = action == GreeterPowerAction.Reboot
            ? await _options.Power.RebootAsync(_lifetime.Token).ConfigureAwait(true)
            : await _options.Power.PowerOffAsync(_lifetime.Token).ConfigureAwait(true);

        ClearBusy();
        if (outcome.TryGetError(out var error))
        {
            Fail(error);
        }
        else
        {
            Render();
        }
    }

    private void OnUserSelected(string userName)
    {
        if (Volatile.Read(ref _disposed) != 0 || _busy)
        {
            return;
        }

        Dispatch(() => SelectUserAsync(userName));
    }

    private void OnSessionSelected(string sessionName)
    {
        if (Volatile.Read(ref _disposed) != 0 || _busy)
        {
            return;
        }

        Dispatch(() => SelectSessionAsync(sessionName));
    }

    private void OnBrightnessChanged(int percent)
    {
        if (Volatile.Read(ref _loaded) == 0 || Volatile.Read(ref _disposed) != 0 || _busy)
        {
            return;
        }

        QueueLevel(percent, brightness: true);
    }

    private void OnAudioChanged(int percent)
    {
        if (Volatile.Read(ref _loaded) == 0 || Volatile.Read(ref _disposed) != 0 || _busy)
        {
            return;
        }

        QueueLevel(percent, brightness: false);
    }

    private void QueueLevel(int percent, bool brightness)
    {
        var minimum = brightness ? QuickStatus.MinimumBrightnessPercent : 0;
        var clamped = Math.Clamp(percent, minimum, 100);
        Task? pump = null;
        lock (_levelGate)
        {
            if (_lifetime.IsCancellationRequested)
            {
                return;
            }

            if (brightness)
            {
                _pendingBrightness = clamped;
            }
            else
            {
                _pendingAudio = clamped;
            }

            if (_levelPumpRunning)
            {
                return;
            }

            _levelPumpRunning = true;
            pump = PumpLevelsAsync(_lifetime.Token);
            _levelPump = pump;
        }
    }

    private async Task PumpLevelsAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                int? brightness;
                int? audio;
                lock (_levelGate)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        _pendingBrightness = null;
                        _pendingAudio = null;
                        _levelPumpRunning = false;
                        return;
                    }

                    brightness = _pendingBrightness;
                    audio = _pendingAudio;
                    _pendingBrightness = null;
                    _pendingAudio = null;
                    if (brightness is null && audio is null)
                    {
                        _levelPumpRunning = false;
                        return;
                    }
                }

                if (brightness is int brightnessValue)
                {
                    await ApplyLevelAsync(brightnessValue, brightness: true, cancellationToken).ConfigureAwait(true);
                }

                if (audio is int audioValue)
                {
                    await ApplyLevelAsync(audioValue, brightness: false, cancellationToken).ConfigureAwait(true);
                }
            }
        }
        catch (OperationCanceledException)
        {
            lock (_levelGate)
            {
                _pendingBrightness = null;
                _pendingAudio = null;
                _levelPumpRunning = false;
            }
        }
        catch (Exception exception)
        {
            lock (_levelGate)
            {
                _pendingBrightness = null;
                _pendingAudio = null;
                _levelPumpRunning = false;
            }

            _options.Report?.Invoke(exception);
        }
    }

    private async Task ApplyLevelAsync(int percent, bool brightness, CancellationToken cancellationToken)
    {
        var outcome = brightness
            ? await _options.Controls.SetBrightnessAsync(percent, cancellationToken).ConfigureAwait(true)
            : await _options.Controls.SetAudioAsync(percent, cancellationToken).ConfigureAwait(true);
        if (cancellationToken.IsCancellationRequested || Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        if (outcome.TryGetError(out var error))
        {
            ShowQuickControlError(error);
            return;
        }

        _snapshot = _snapshot with
        {
            BrightnessPercent = outcome.Value.BrightnessPercent,
            AudioPercent = outcome.Value.AudioPercent,
        };
        Render();
    }

    private void ShowQuickControlError(CoreError error)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        _snapshot = _snapshot with { Banner = Describe(error) };
        View.ShowError(error);
        Render();
    }

    private Task SelectSessionAsync(string sessionName)
    {
        if (!_sessions.Any(session => session.Name == sessionName))
        {
            return Task.CompletedTask;
        }

        _snapshot = _snapshot with { SelectedSession = sessionName, Banner = null };
        Render();
        View.FocusPassword();
        return Task.CompletedTask;
    }

    private async Task SelectUserAsync(string userName)
    {
        var remembered = await Task.Run(() => LastSessionOf(userName)).ConfigureAwait(true);
        _snapshot = _snapshot with
        {
            SelectedUser = userName,
            Banner = null,
            SelectedSession = ResolveSession(remembered),
        };

        View.ClearPassword();
        Render();
        View.FocusPassword();
    }

    private async Task SubmitAsync()
    {
        if (_busy || Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        var user = _snapshot.SelectedUser;
        var session = _sessions.FirstOrDefault(candidate => candidate.Name == _snapshot.SelectedSession);
        if (user is null || session is null)
        {
            return;
        }

        var password = View.Password;
        if (password.Length == 0)
        {
            Fail(new CoreError(PresenterErrorCodes.PasswordRequired, "Enter the password."));
            return;
        }

        _busy = true;
        View.SetBusy(true);
        _snapshot = _snapshot with { Busy = true };
        Render();
        await Task.Yield();

        var started = false;
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        budget.CancelAfter(_options.ExchangeTimeout);
        try
        {
            started = await AuthenticateAsync(user, session, password, budget.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            View.ClearPassword();
            ClearBusy();
            if (!_lifetime.IsCancellationRequested)
            {
                Fail(new CoreError(GreetdErrorCodes.ReadFailed, "greetd did not answer in time."));
            }
        }
        catch (Exception exception) when (IsCatchable(exception))
        {
            ClearBusy();
            Fail(new CoreError(
                GreetdErrorCodes.AuthenticationFailed,
                $"The authentication stopped abruptly ({exception.GetType().Name})."));
        }
        finally
        {
            ClearBusy();
            Render();
        }

        if (started)
        {
            try
            {
                SessionStarted?.Invoke();
            }
            catch (Exception exception)
            {
                _options.Report?.Invoke(exception);
            }
        }
    }

    private async Task<bool> AuthenticateAsync(string user, GreeterSession session, string password, CancellationToken cancellationToken)
    {
        var connected = await _options.Connect(cancellationToken).ConfigureAwait(true);
        if (connected.TryGetError(out var connectError))
        {
            Fail(connectError);
            return false;
        }

        await using var client = connected.Value;
        _client = client;
        var started = false;
        try
        {
            var reply = await client.CreateSessionAsync(user, cancellationToken).ConfigureAwait(true);
            if (!await AnswerAsync(client, reply, password, cancellationToken).ConfigureAwait(true))
            {
                return false;
            }

            var outcome = await client.StartSessionAsync(session.Command, SessionEnvironment(session), cancellationToken).ConfigureAwait(true);
            if (outcome.TryGetError(out var startError))
            {
                Fail(startError);
                return false;
            }

            if (outcome.Value.Kind != GreetdReplyKind.Success)
            {
                Fail(new CoreError(GreetdErrorCodes.SessionFailed, outcome.Value.Message));
                return false;
            }

            await Task.Run(() => _options.LastSessions.Write(user, session.Name)).ConfigureAwait(true);
            View.ClearPassword();
            _snapshot = _snapshot with { Banner = null };
            Render();
            await View.FadeOutAsync(HandoverFade, cancellationToken).ConfigureAwait(true);
            started = true;
            return true;
        }
        finally
        {
            if (!started)
            {
                await CancelBestEffortAsync(client).ConfigureAwait(true);
            }

            _client = null;
        }
    }

    internal static IReadOnlyList<string> SessionEnvironment(GreeterSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        var environment = new List<string>(3);
        if (session.DesktopNames.Length > 0)
        {
            environment.Add($"XDG_CURRENT_DESKTOP={session.DesktopNames}");
        }

        var desktop = DesktopId(session);
        if (desktop.Length > 0)
        {
            environment.Add($"XDG_SESSION_DESKTOP={desktop}");
        }

        environment.Add(session.Kind == GreeterSessionKind.Wayland ? "XDG_SESSION_TYPE=wayland" : "XDG_SESSION_TYPE=x11");
        return environment;
    }

    private static string DesktopId(GreeterSession session)
    {
        var source = Path.GetFileNameWithoutExtension(session.Source);
        if (!string.IsNullOrWhiteSpace(source))
        {
            return source.Trim().ToLowerInvariant();
        }

        return session.Name.Trim().ToLowerInvariant().Replace(' ', '-');
    }

    private async Task<bool> AnswerAsync(GreetdClient client, Result<GreetdReply> reply, string password, CancellationToken cancellationToken)
    {
        var pamMessage = string.Empty;
        for (var answers = 0; answers <= _options.MaximumAnswers; answers++)
        {
            if (reply.TryGetError(out var error))
            {
                Fail(error);
                return false;
            }

            var value = reply.Value;
            if (value.Kind == GreetdReplyKind.Success)
            {
                return true;
            }

            if (value.Kind == GreetdReplyKind.Failure)
            {
                Fail(value.IsAuthenticationFailure
                    ? new CoreError(GreetdErrorCodes.AuthenticationFailed, pamMessage)
                    : new CoreError(GreetdErrorCodes.SessionFailed, value.Message));
                return false;
            }

            if (value.AuthKind == GreetdAuthKind.Error && value.Message.Length > 0)
            {
                pamMessage = value.Message;
            }

            reply = await client.RespondAsync(value.ExpectsSecret ? password : string.Empty, cancellationToken).ConfigureAwait(true);
        }

        Fail(new CoreError(GreetdErrorCodes.UnexpectedMessage, "greetd asked more questions than a login should."));
        return false;
    }

    private async ValueTask CancelPendingAsync()
    {
        var client = _client;
        _client = null;
        if (client is null)
        {
            return;
        }

        await CancelBestEffortAsync(client).ConfigureAwait(true);
        await client.DisposeAsync().ConfigureAwait(true);
    }

    private static async ValueTask CancelBestEffortAsync(GreetdClient client)
    {
        using var budget = new CancellationTokenSource(ShutdownBudget);
        try
        {
            await client.CancelSessionAsync(budget.Token).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
        }
    }

    private void ClearBusy()
    {
        _busy = false;
        View.SetBusy(false);
        _snapshot = _snapshot with { Busy = false };
    }

    private void Fail(CoreError error)
    {
        ClearBusy();
        _snapshot = _snapshot with { Banner = Describe(error) };
        View.ShowError(error);
        View.ClearPassword();
        View.FocusPassword();
        Render();
    }

    private void Dispatch(Func<Task> work) => _ = RunGuardedAsync(work);

    private async Task RunGuardedAsync(Func<Task> work)
    {
        try
        {
            await work().ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            _options.Report?.Invoke(exception);
        }
    }

    private void Render()
    {
        if (Volatile.Read(ref _disposed) == 0)
        {
            View.Render(_snapshot);
        }
    }

    private static string Describe(CoreError error) => error.Code switch
    {
        GreetdErrorCodes.AuthenticationFailed when error.Message.Length > 0 => error.Message,
        GreetdErrorCodes.AuthenticationFailed => "Authentication failed. Try again.",
        GreetdErrorCodes.ConnectFailed => "The authentication service is unreachable.",
        GreetdErrorCodes.SessionFailed when error.Message.Length > 0 => error.Message,
        GreetdErrorCodes.SessionFailed => "The session could not be started.",
        PresenterErrorCodes.PasswordRequired => "Enter the password.",
        PowerErrorCodes.Refused => "The machine refused the request.",
        PowerErrorCodes.Unavailable => "The machine cannot be powered from here.",
        _ => error.Message,
    };

    private static bool IsCatchable(Exception exception) => exception is not OutOfMemoryException;
}
