// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;
using Greetings.App.Presenters;
using Greetings.App.Views;
using Greetings.Core.Adapters;
using Greetings.Core.Branding;
using Greetings.Core.Control;
using Greetings.Core.Greetd;

namespace Greetings.App;

internal sealed class CompositionRoot
{
    internal CompositionRoot()
    {
        Branding = new BrandingLoader();
        Users = new PasswdUserDirectory();
        Sessions = new DesktopSessionDirectory();
        LastSessions = new LastSessionStore();
        Power = new LogindPowerService();
        Status = new SystemStatusReader(new ProcStatusSource(), new UPowerBatteryReader());
        Controls = new UnixControlClient(ControlEndpoints.ResolveSocketPath(Environment.GetEnvironmentVariable));
        Network = new NetworkStatusReader();
        NetworkEvents = new NetworkManagerChangeSource();
        Presence = new LogindUserSessionPresence();
    }

    internal BrandingLoader Branding { get; }

    internal IUserDirectory Users { get; }

    internal ISessionDirectory Sessions { get; }

    internal ILastSessionStore LastSessions { get; }

    internal SystemStatusReader Status { get; }

    internal IPowerService Power { get; }

    internal IQuickControl Controls { get; }

    internal INetworkStatusReader Network { get; }

    internal INetworkChangeSource NetworkEvents { get; }

    internal IUserSessionPresence Presence { get; }

    internal BrandingConfig LoadBranding() => Branding.Load().ValueOr(BrandingConfig.Default);

    internal GreeterPresenter CreatePresenter(IGreeterView view, Action<Exception>? report) => new(
        view,
        new GreeterPresenterOptions
        {
            Connect = ConnectAsync,
            Users = Users,
            Sessions = Sessions,
            Status = Status,
            LastSessions = LastSessions,
            Power = Power,
            Controls = Controls,
            Network = Network,
            NetworkEvents = NetworkEvents,
            Presence = Presence,
            Branding = Branding,
            Report = report,
        });

    private static ValueTask<Result<GreetdClient>> ConnectAsync(CancellationToken cancellationToken) =>
        GreetdClient.ConnectAsync(
            GreetdEndpoints.ResolveSocketPath(Environment.GetEnvironmentVariable),
            cancellationToken);
}
