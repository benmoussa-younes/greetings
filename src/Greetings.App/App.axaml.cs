// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Core.UI.Hosting;

namespace Greetings.App;

public partial class App : CoreApplication
{
    private PosixSignalRegistration? _sigterm;
    private PosixSignalRegistration? _sigint;
    private PosixSignalRegistration? _sigcont;

    protected override string ApplicationId => Program.ApplicationId;

    public override void Initialize()
    {
        base.Initialize();
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop && Program.Host is { } host)
        {
            host.Attach(this);

            var root = new CompositionRoot();
            desktop.MainWindow = new GreeterWindow(root, exception => host.CrashLog.Write(exception, "greeter"));
            desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;

            _sigterm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, OnSessionEnded);
            _sigint = PosixSignalRegistration.Create(PosixSignal.SIGINT, OnSessionEnded);
            desktop.Exit += (_, _) =>
            {
                _sigterm?.Dispose();
                _sigint?.Dispose();
                _sigcont?.Dispose();
            };
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime single && Program.Host is { } drmHost)
        {
            drmHost.Attach(this);

            var drm = new DrmGreeter(new CompositionRoot(), exception => drmHost.CrashLog.Write(exception, "greeter"));
            Program.Drm = drm;
            single.MainView = drm.Root;
            _ = drm.StartAsync();
            _sigterm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, OnSessionEnded);
            _sigint = PosixSignalRegistration.Create(PosixSignal.SIGINT, OnSessionEnded);
            _sigcont = PosixSignalRegistration.Create(PosixSignal.SIGCONT, OnResumed);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static void OnSessionEnded(PosixSignalContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.Cancel = true;
        Dispatcher.UIThread.Post(async () =>
        {
            var current = Application.Current?.ApplicationLifetime;
            if (current is IClassicDesktopStyleApplicationLifetime lifetime)
            {
                if (lifetime.MainWindow is GreeterWindow window)
                {
                    await window.ShutdownAsync().ConfigureAwait(true);
                }

                lifetime.Shutdown();
            }
            else
            {
                (current as IControlledApplicationLifetime)?.Shutdown();
            }
        });
    }

    private static void OnResumed(PosixSignalContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Cancel = true;
        var at = Environment.TickCount64;
        Dispatcher.UIThread.Post(() =>
        {
            Program.Drm?.Resume();
            Program.ResumeInput(at);
        });
    }
}
