// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Core.Diagnostics;
using Greetings.App.Branding;
using Greetings.App.Presenters;
using Greetings.App.Views;

namespace Greetings.App;

internal sealed class GreeterWindow : Window
{
    private readonly GreeterPresenter _presenter;
    private readonly Bitmap _background;
    private readonly Bitmap _logo;
    private readonly Bitmap _badge;
    private readonly Action<Exception>? _report;
    private int _stopped;

    internal GreeterWindow(CompositionRoot root, Action<Exception>? report)
    {
        ArgumentNullException.ThrowIfNull(root);

        _report = report;
        var branding = root.LoadBranding();
        _background = BrandingAssets.LoadBackground(branding).Image;
        _logo = BrandingAssets.LoadLogo(branding).Image;
        _badge = BrandingAssets.LoadBadge(branding).Image;

        var view = new GreeterView();
        view.ApplyBranding(branding, _logo, _badge);

        _presenter = root.CreatePresenter(view, report);
        _presenter.SessionStarted += OnSessionStarted;

        Title = branding.Title;
        Background = new ImageBrush(_background) { Stretch = Stretch.UniformToFill };
        Content = view;
        WindowDecorations = Avalonia.Controls.WindowDecorations.None;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = new PixelPoint(0, 0);
        CanResize = false;
        ShowInTaskbar = false;

        if (Screens.Primary is { } screen)
        {
            Width = screen.Bounds.Width / screen.Scaling;
            Height = screen.Bounds.Height / screen.Scaling;
        }

        Opened += OnOpened;
        Activated += OnActivated;
        Closed += OnClosed;
    }

    internal GreeterPresenter Greeter => _presenter;

    internal async Task ShutdownAsync()
    {
        if (Interlocked.Exchange(ref _stopped, 1) != 0)
        {
            return;
        }

        try
        {
            await _presenter.DisposeAsync().ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            _report?.Invoke(exception);
        }

        _background.Dispose();
        _logo.Dispose();
        _badge.Dispose();
    }

    private void OnSessionStarted() => Close();

    private void OnOpened(object? sender, EventArgs e) => _ = StartAsync();

    private void OnActivated(object? sender, EventArgs e) =>
        (Content as GreeterView)?.FocusPassword();

    private void OnClosed(object? sender, EventArgs e) => _ = ShutdownAsync();

    private async Task StartAsync()
    {
        try
        {
            await _presenter.InitializeAsync().ConfigureAwait(true);
            await _presenter.ActivateAsync().ConfigureAwait(true);
            Program.Host?.Logger.Log(LogLevel.Information, $"greeter ready after {Program.ElapsedMilliseconds} ms");
        }
        catch (Exception exception)
        {
            _report?.Invoke(exception);
        }
    }
}
