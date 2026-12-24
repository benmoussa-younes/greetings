// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;
using Greetings.Core.Adapters;
using Microsoft.Win32.SafeHandles;

namespace Greetings.Daemon;

internal interface ISessionLifecycle
{
    bool OnSessionStarting(string user);

    void OnSessionEnded(int status);

    void OnFramePresented();
}

[SupportedOSPlatform("linux")]
internal sealed class LoginLoop : ISessionLifecycle, IDisposable
{
    private readonly DaemonOptions _options;
    private readonly DeviceGrantService _grants;
    private readonly IWorkerSessionFactory _factory;
    private readonly object _gate = new();
    private readonly int _greeterTerminal;
    private readonly int _sessionTerminal;
    private readonly long _startedAt = Environment.TickCount64;
    private readonly ServiceNotifier _notifier = new(Environment.GetEnvironmentVariable);
    private SafeFileHandle? _heldCard;
    private DrmCurtain? _curtain;
    private DrmCurtain? _pendingCurtain;
    private long _lastWatchdog;
    private string? _sessionUser;
    private volatile string? _adopted;
    private int _sessionStarted;
    private volatile bool _listening;
    private volatile bool _stopping;
    private long _greeterStartedAt;
    private long _greeterBlockedUntil;

    private const long ClaimWindow = 20_000;

    private const long GreeterMinimumLifetime = 5000;

    private const long GreeterRespawnDelay = 1000;

    private const long SessionRecordBudget = 2000;

    private const long GraphicsBudget = 500;

    private const long GraphicsQuiet = 50;

    private const int MonitorInterval = 100;

    private const int ConsoleGuardInterval = 5;

    private const int ConsoleClearInterval = 100;

    private const long PlymouthExitBudget = 1000;

    private const int PlymouthExitPoll = 20;

    private const string PlymouthPidPath = "/run/plymouth/pid";

    private long _lastConsoleClear;
    private IVtOwnership? _terminal;
    private int _greeter;
    private bool _aclsApplied;
    private string? _sessionAclUser;
    private volatile bool _sessionRunning;
    private int _disposed;

    internal LoginLoop(DaemonOptions options, DeviceGrantService grants, IWorkerSessionFactory factory)
    {
        _options = options;
        _grants = grants;
        _factory = factory;
        _greeterTerminal = TerminalNumber(options.VtDevice);
        _sessionTerminal = TerminalNumber(options.SessionVtDevice);
        _grants.PrepareCard = PrepareCardForGrant;
        _grants.BeforeGrant = ReleaseHeldCardForGrant;
        _grants.AfterMaster = ActivateCurtainForGrant;
    }

    internal string? SessionUser => Volatile.Read(ref _sessionUser);

    internal Func<int, (string Id, string User)?> SessionLookup { get; set; } = LogindSessionState.TryFindSession;

    internal Func<string, bool> UnlockSession { get; set; } = LogindUnlock.TryUnlock;

    internal Func<string, bool> LockSession { get; set; } = LogindLock.TryLock;

    internal Func<bool> SleepPending { get; set; } = static () => false;

    internal Func<bool> ShutdownPending { get; set; } = static () => false;

    internal Func<IReadOnlyList<string>, int> RunSetfacl { get; set; } =
        static arguments => WorkerSpawn.Run("/usr/bin/setfacl", arguments);

    internal Func<bool> PlymouthRunning { get; set; } = static () => File.Exists(PlymouthPidPath);

    internal Func<long> Clock { get; set; } = static () => Environment.TickCount64;

    internal Action<int> Sleep { get; set; } = Thread.Sleep;

    internal long PlymouthWaitBudget { get; set; } = PlymouthExitBudget;

    internal int PlymouthPollInterval { get; set; } = PlymouthExitPoll;

    internal bool AllowsDeviceGrant(int peerPid)
    {
        lock (_gate)
        {
            return _greeter != 0 &&
                peerPid == _greeter &&
                !_sessionRunning &&
                _adopted is null &&
                Volatile.Read(ref _sessionStarted) == 0;
        }
    }

    internal IVtOwnership? Terminal
    {
        get => _terminal;
        set => _terminal = value;
    }

    internal int Run(CancellationToken cancellationToken, Action? afterListening = null)
    {
        using var stopRegistration = cancellationToken.Register(() => _stopping = true);
        var claimed = VtOwnership.Claim(_options.VtDevice);
        if (claimed.TryGetError(out var error))
        {
            Console.Error.WriteLine($"greetingsd: {error.Code}: {error.Message}");
            return 1;
        }

        var terminal = claimed.Value;
        _terminal = terminal;
        var guard = new Thread(() => GuardConsole(cancellationToken))
        {
            IsBackground = true,
            Name = "vt-guard",
        };
        guard.Start();
        QuitPlymouth();
        WaitForPlymouthExit();
        if (!terminal.Reclaim())
        {
            Console.Error.WriteLine("greetingsd: the terminal could not be reclaimed after Plymouth.");
        }
        if (SessionLookup(_greeterTerminal) is { } adopted)
        {
            Adopt(adopted.User);
        }

        var greeterAccount = Account.Lookup("greetings");
        if (greeterAccount.TryGetError(out var accountError))
        {
            Console.Error.WriteLine($"greetingsd: {accountError.Code}: {accountError.Message}");
            return 1;
        }

        var devicePeers = new PeerPolicy(greeterAccount.Value.UserId, AllowsDeviceGrant);
        var protocolPeers = new PeerPolicy(greeterAccount.Value.UserId, allowRoot: true);
        _grants.GrantGate = AllowsDeviceGrant;
        var monitor = new Thread(() => Monitor(cancellationToken))
        {
            IsBackground = true,
            Name = "vt-monitor",
        };
        monitor.Start();

        try
        {
            return DaemonSocket.Listen(_options, _grants, _factory, this, cancellationToken, () =>
            {
                _listening = true;
                if (_adopted is null)
                {
                    ActivateGreeterTerminal();
                    StartGreeter();
                }

                afterListening?.Invoke();
                _notifier.Ready();
            }, devicePeers, protocolPeers);
        }
        finally
        {
            _stopping = true;
            StopGreeter();
            _terminal?.Dispose();
            _terminal = null;
        }
    }

    public bool OnSessionStarting(string user)
    {
        ArgumentException.ThrowIfNullOrEmpty(user);

        if (_adopted is not null || Interlocked.Exchange(ref _sessionStarted, 1) != 0)
        {
            return false;
        }

        _sessionRunning = true;
        _adopted = null;
        Volatile.Write(ref _sessionUser, user);
        ApplySessionAcls(user);
        var taken = _grants.TakeCard();
        if (taken is not null)
        {
            _heldCard?.Dispose();
            _heldCard = taken;
        }

        PauseGreeter();
        if (_heldCard is not null)
        {
            _ = DrmControl.TryDropMaster((int)_heldCard.DangerousGetHandle());
        }

        if (_sessionTerminal != _greeterTerminal)
        {
            _ = VtOwnership.TrySetConsoleMode(_options.SessionVtDevice, graphics: true);
            _terminal?.Activate(_sessionTerminal);
        }
        else
        {
            _terminal?.SetGraphics();
            _terminal?.Clear();
        }

        return true;
    }

    public void OnSessionEnded(int status)
    {
        var started = Environment.TickCount64;
        Console.Error.WriteLine($"greetingsd: the session ended ({status}); the greeter returns.");
        _ = Interlocked.Exchange(ref _sessionStarted, 0);
        RevokeSessionAcls();
        if (_sessionTerminal != _greeterTerminal)
        {
            _ = VtOwnership.TrySetConsoleMode(_options.SessionVtDevice, graphics: false);
        }

        ReclaimGraphics();
        TakeMaster();
        ShowCurtain();
        var shuttingDown = false;
        try
        {
            shuttingDown = ShutdownPending();
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"greetingsd: could not check the shutdown state ({exception.GetType().Name}).");
        }

        if (shuttingDown)
        {
            Console.Error.WriteLine("greetingsd: the system is shutting down; the greeter stays paused.");
            _sessionRunning = false;
            Volatile.Write(ref _sessionUser, null);
            _adopted = null;
            return;
        }

        WaitForSessionRecord();
        StopGreeter(immediate: true, wait: false, keepAcls: true);
        if (_sessionTerminal != _greeterTerminal)
        {
            _ = _terminal?.Activate(_greeterTerminal);
        }

        _sessionRunning = false;
        Volatile.Write(ref _sessionUser, null);
        _adopted = null;
        StartGreeter();
        Console.Error.WriteLine($"greetingsd: handover_ms total={Environment.TickCount64 - started}");
    }

    private void ShowCurtain()
    {
        SafeFileHandle? card;
        lock (_gate)
        {
            card = _heldCard;
        }

        if (card is null)
        {
            return;
        }

        _curtain ??= new DrmCurtain();
        if (!_curtain.Show((int)card.DangerousGetHandle()))
        {
            Console.Error.WriteLine("greetingsd: the handover background could not be shown.");
        }
    }

    private void PrepareCardForGrant(int descriptor)
    {
        var curtain = new DrmCurtain();
        if (!curtain.Prepare(descriptor))
        {
            curtain.Dispose();
            Console.Error.WriteLine("greetingsd: the handover background could not be prepared.");
            return;
        }

        lock (_gate)
        {
            _pendingCurtain?.Dispose();
            _pendingCurtain = curtain;
        }
    }

    private void ReleaseHeldCardForGrant()
    {
        SafeFileHandle? held;
        DrmCurtain? curtain;
        lock (_gate)
        {
            held = _heldCard;
            _heldCard = null;
            curtain = _curtain;
            _curtain = null;
        }

        curtain?.Dispose();
        if (held is null)
        {
            return;
        }

        var descriptor = (int)held.DangerousGetHandle();
        _ = DrmControl.TryDropMaster(descriptor);
        held.Dispose();
        Console.Error.WriteLine("greetingsd: released the display card for the new greeter.");
    }

    private void ActivateCurtainForGrant(int descriptor)
    {
        DrmCurtain? curtain;
        lock (_gate)
        {
            curtain = _pendingCurtain;
            _pendingCurtain = null;
            _curtain = curtain;
        }

        if (curtain is null || !curtain.Show(descriptor))
        {
            Console.Error.WriteLine("greetingsd: the handover background could not be shown.");
        }
    }

    public void OnFramePresented()
    {
    }

    private void WaitForSessionRecord()
    {
        var terminal = _terminal;
        var deadline = Environment.TickCount64 + SessionRecordBudget;
        while (Environment.TickCount64 < deadline)
        {
            if (terminal is not null && terminal.ConsoleMode() != 1)
            {
                _ = terminal.Reclaim();
            }

            if (SessionLookup(_sessionTerminal) is null)
            {
                return;
            }

            Thread.Sleep(10);
        }
    }

    private void ReclaimGraphics()
    {
        var terminal = _terminal;
        if (terminal is null)
        {
            return;
        }

        if (!terminal.Reclaim())
        {
            Console.Error.WriteLine("greetingsd: the terminal did not accept the graphics reclaim.");
        }

        var deadline = Environment.TickCount64 + GraphicsBudget;
        var quietUntil = Environment.TickCount64 + GraphicsQuiet;
        while (Environment.TickCount64 < deadline)
        {
            if (terminal.ConsoleMode() != 1)
            {
                _ = terminal.Reclaim();
                quietUntil = Environment.TickCount64 + GraphicsQuiet;
            }

            if (Environment.TickCount64 >= quietUntil)
            {
                return;
            }

            Thread.Sleep(5);
        }

        Console.Error.WriteLine("greetingsd: the console did not stay in graphics mode.");
    }

    private bool TakeMaster()
    {
        SafeFileHandle? card;
        lock (_gate)
        {
            card = _heldCard;
        }

        if (card is null)
        {
            return true;
        }

        var descriptor = (int)card.DangerousGetHandle();
        var deadline = Environment.TickCount64 + GraphicsBudget;
        while (Environment.TickCount64 < deadline)
        {
            if (DrmControl.TrySetMaster(descriptor))
            {
                return true;
            }

            Thread.Sleep(5);
        }

        return false;
    }

    internal void Adopt(string user)
    {
        ArgumentException.ThrowIfNullOrEmpty(user);

        _adopted = user;
        _sessionRunning = true;
        Volatile.Write(ref _sessionUser, user);
        ApplySessionAcls(user);
        Console.Error.WriteLine($"greetingsd: the session of {user} is already running; the greeter waits.");
    }

    internal bool Unlock(string user)
    {
        ArgumentException.ThrowIfNullOrEmpty(user);

        if (user != SessionUser)
        {
            return false;
        }

        if (SessionLookup(_greeterTerminal) is not { } session)
        {
            Console.Error.WriteLine("greetingsd: no session was found to unlock.");
            return false;
        }

        if (session.User != user)
        {
            Console.Error.WriteLine("greetingsd: the terminal session belongs to another account.");
            return false;
        }

        var unlocked = UnlockSession(session.Id);
        if (unlocked)
        {
            var sleepStarted = true;
            try
            {
                sleepStarted = SleepPending();
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine($"greetingsd: could not check the sleep state ({exception.GetType().Name}).");
            }

            if (sleepStarted)
            {
                _ = LockSession(session.Id);
                Console.Error.WriteLine("greetingsd: the system started preparing for sleep; the session stays locked.");
                return false;
            }
        }

        Console.Error.WriteLine(unlocked
            ? $"greetingsd: the session of {user} was unlocked."
            : $"greetingsd: the session of {user} was not unlocked.");
        return unlocked;
    }

    internal void CheckAdopted()
    {
        var adopted = _adopted;
        if (adopted is null)
        {
            return;
        }

        if (SessionLookup(_greeterTerminal) is null)
        {
            Console.Error.WriteLine($"greetingsd: the adopted session of {adopted} ended; the greeter returns.");
            OnSessionEnded(0);
        }
    }

    internal void GuardConsole()
    {
        var terminal = _terminal;
        if (terminal is null)
        {
            return;
        }

        if (terminal.ConsoleMode() != 1)
        {
            _ = terminal.SetGraphics();
            terminal.Clear();
            _lastConsoleClear = Environment.TickCount64;
            return;
        }

        var now = Environment.TickCount64;
        if (now - _lastConsoleClear < ConsoleClearInterval)
        {
            return;
        }

        _lastConsoleClear = now;
        terminal.Clear();
    }

    private void GuardConsole(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested && !_stopping)
        {
            GuardConsole();
            Thread.Sleep(ConsoleGuardInterval);
        }
    }

    private static void QuitPlymouth()
    {
        if (File.Exists("/usr/bin/plymouth"))
        {
            _ = WorkerSpawn.Run("/usr/bin/plymouth", ["quit", "--retain-splash"]);
        }
    }

    internal bool WaitForPlymouthExit()
    {
        if (!PlymouthRunning())
        {
            return true;
        }

        var deadline = Clock() + PlymouthWaitBudget;
        while (Clock() < deadline)
        {
            Sleep(PlymouthPollInterval);
            if (!PlymouthRunning())
            {
                return true;
            }
        }

        Console.Error.WriteLine($"greetingsd: plymouthd did not exit within {PlymouthWaitBudget} ms; continuing the handoff.");
        return false;
    }

    internal void ReleaseHeldCardForGreeter()
    {
        if (_heldCard is not { } held)
        {
            return;
        }

        _heldCard = null;
        _ = DrmControl.TryDropMaster((int)held.DangerousGetHandle());
        held.Dispose();
        Console.Error.WriteLine("greetingsd: released the held card for the new greeter.");
    }

    private void ReleaseHeldCard()
    {
        SafeFileHandle? card;
        lock (_gate)
        {
            card = _heldCard;
            _heldCard = null;
        }

        card?.Dispose();
    }

    private void Monitor(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            Thread.Sleep(MonitorInterval);
            if (cancellationToken.IsCancellationRequested || _stopping)
            {
                return;
            }

            CheckAdopted();

            if (Environment.TickCount64 - _lastWatchdog >= 1000)
            {
                _lastWatchdog = Environment.TickCount64;
                _notifier.Watchdog();
            }

            var active = _terminal?.ActiveTerminal() ?? -1;
            if (active == _greeterTerminal && !_sessionRunning)
            {
                _terminal?.SetGraphics();
                StartGreeter();
            }
            else if (active != _greeterTerminal && !_sessionRunning)
            {
                StopGreeter();
                if (Environment.TickCount64 - _startedAt < ClaimWindow)
                {
                    ActivateGreeterTerminal();
                }
            }
        }
    }

    private void ActivateGreeterTerminal()
    {
        var active = _terminal?.ActiveTerminal() ?? -1;
        if (active > 0 && active != _greeterTerminal && active != _sessionTerminal)
        {
            _ = VtOwnership.TrySetConsoleMode($"/dev/tty{active}", graphics: false);
        }

        _ = _terminal?.Activate(_greeterTerminal);
    }

    private void StartGreeter()
    {
        lock (_gate)
        {
            if (_greeter != 0 || _sessionRunning || !_listening || _stopping || Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            if (Environment.TickCount64 < _greeterBlockedUntil)
            {
                return;
            }

            if (_terminal?.ActiveTerminal() != _greeterTerminal)
            {
                return;
            }

            var keyboard = HostKeyboardSettings.Read().ValueOr(HostKeyboardSettings.None);
            var environment = new List<string>();
            if (keyboard.Model.Length > 0)
            {
                environment.Add($"XKB_DEFAULT_MODEL={keyboard.Model}");
            }

            if (keyboard.Layout.Length > 0)
            {
                environment.Add($"XKB_DEFAULT_LAYOUT={keyboard.Layout}");
            }

            if (keyboard.Variant.Length > 0)
            {
                environment.Add($"XKB_DEFAULT_VARIANT={keyboard.Variant}");
            }

            if (keyboard.Options.Length > 0)
            {
                environment.Add($"XKB_DEFAULT_OPTIONS={keyboard.Options}");
            }

            if (_heldCard is null)
            {
                ReleaseHeldCardForGreeter();
            }

            ApplyAcls();
            var started = WorkerSpawn.Spawn(
                "/proc/self/exe",
                ["--greeter-launch", "greetings", _options.GreeterCommand, "--", "--devices", _options.SocketPath],
                -1,
                -1,
                environment);
            if (started.TryGetError(out var error))
            {
                Console.Error.WriteLine($"greetingsd: the greeter was not started ({error.Code}: {error.Message}).");
                return;
            }

            _greeter = started.Value;
            _greeterStartedAt = Environment.TickCount64;
            var process = started.Value;
            new Thread(() => WatchGreeter(process))
            {
                IsBackground = true,
                Name = "greeter-watch",
            }.Start();
        }
    }

    private void ApplyAcls()
    {
        if (_grants.Inputs.Count == 0 || _aclsApplied)
        {
            return;
        }

        var arguments = new List<string> { "-m", "u:greetings:r" };
        arguments.AddRange(_grants.Inputs);
        if (RunSetfacl(arguments) != 0)
        {
            Console.Error.WriteLine("greetingsd: the greeter has no access to the input devices; the keyboard will be dead.");
            return;
        }

        _aclsApplied = true;
    }

    private void RevokeAcls()
    {
        if (_grants.Inputs.Count == 0 || !_aclsApplied)
        {
            return;
        }

        var arguments = new List<string> { "-x", "u:greetings" };
        arguments.AddRange(_grants.Inputs);
        _ = RunSetfacl(arguments);
        _aclsApplied = false;
    }

    private void ApplySessionAcls(string user)
    {
        if (_grants.Inputs.Count == 0 || string.IsNullOrWhiteSpace(user))
        {
            return;
        }

        if (string.Equals(_sessionAclUser, user, StringComparison.Ordinal))
        {
            return;
        }

        RevokeSessionAcls();
        var arguments = new List<string> { "-m", string.Concat("u:", user, ":r") };
        arguments.AddRange(_grants.Inputs);
        if (RunSetfacl(arguments) != 0)
        {
            Console.Error.WriteLine($"greetingsd: {user} has no access to the input devices; the session mouse and keyboard will not work.");
            return;
        }

        _sessionAclUser = user;
    }

    private void RevokeSessionAcls()
    {
        var user = _sessionAclUser;
        _sessionAclUser = null;
        if (user is null || _grants.Inputs.Count == 0)
        {
            return;
        }

        var arguments = new List<string> { "-x", string.Concat("u:", user) };
        arguments.AddRange(_grants.Inputs);
        _ = RunSetfacl(arguments);
    }

    private void WatchGreeter(int process)
    {
        var status = NativeChild.Wait(process);
        long startedAt;
        lock (_gate)
        {
            if (_greeter != process)
            {
                return;
            }

            _greeter = 0;
            startedAt = _greeterStartedAt;
        }

        Console.Error.WriteLine($"greetingsd: the greeter exited ({status}).");
        if (Environment.TickCount64 - startedAt < GreeterMinimumLifetime)
        {
            _greeterBlockedUntil = Environment.TickCount64 + GreeterRespawnDelay;
            Console.Error.WriteLine($"greetingsd: the greeter exited within {GreeterMinimumLifetime} ms; the next start waits {GreeterRespawnDelay} ms.");
        }

        if (!_sessionRunning && _terminal?.ActiveTerminal() == _greeterTerminal)
        {
            StartGreeter();
        }
    }

    private void StopGreeter(bool immediate = false, bool wait = true, bool keepAcls = false)
    {
        int process;
        lock (_gate)
        {
            process = _greeter;
            _greeter = 0;
        }

        if (process == 0)
        {
            return;
        }

        if (immediate)
        {
            _ = NativeChild.Kill(process, KillSignal);
            if (!wait)
            {
                if (!keepAcls)
                {
                    RevokeAcls();
                }

                return;
            }

            var deadline = Environment.TickCount64 + StopBudget;
            while (Environment.TickCount64 < deadline && NativeChild.Exists(process) && !NativeChild.TryWait(process, out _))
            {
                Thread.Sleep(1);
            }
        }
        else
        {
            _ = NativeChild.Stop(process);
            var deadline = Environment.TickCount64 + StopBudget;
            while (Environment.TickCount64 < deadline && !NativeChild.TryWait(process, out _))
            {
                Thread.Sleep(50);
            }

            if (!NativeChild.TryWait(process, out _) && NativeChild.Exists(process))
            {
                _ = NativeChild.Kill(process, KillSignal);
                _ = NativeChild.Wait(process);
            }
        }

        if (!keepAcls)
        {
            RevokeAcls();
        }
    }

    private const int PauseBudget = 100;

    private const long StopBudget = 3000;

    private const int KillSignal = 9;

    private void PauseGreeter()
    {
        int process;
        lock (_gate)
        {
            process = _greeter;
        }

        if (process != 0)
        {
            _ = NativeChild.Pause(process);
            if (!NativeChild.WaitForStop(process, PauseBudget))
            {
                Console.Error.WriteLine($"greetingsd: the greeter did not stop within {PauseBudget} ms.");
            }

            Console.Error.WriteLine($"greetingsd: paused the greeter ({process}).");
        }
    }

    private static int TerminalNumber(string device)
    {
        var index = device.LastIndexOf("tty", StringComparison.Ordinal);
        return index >= 0 && int.TryParse(device.AsSpan(index + 3), out var number) ? number : 7;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        StopGreeter();
        _curtain?.Dispose();
        _curtain = null;
        _pendingCurtain?.Dispose();
        _pendingCurtain = null;
        ReleaseHeldCard();
    }
}
