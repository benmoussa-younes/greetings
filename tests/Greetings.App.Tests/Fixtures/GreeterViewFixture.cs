// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Greetings.App.Views;

namespace Greetings.App.Tests.Fixtures;

internal sealed class GreeterViewFixture : IDisposable
{
    internal GreeterViewFixture()
    {
        View = new GreeterView();
        Window = new Window { Content = View, Width = 1280, Height = 800 };
        Window.Show();
    }

    internal Window Window { get; }

    internal GreeterView View { get; }

    internal void Render(GreeterSnapshot snapshot)
    {
        View.Render(snapshot);
        Settle();
    }

    internal void Settle()
    {
        Window.Measure(new Size(1280, 800));
        Window.Arrange(new Rect(0, 0, 1280, 800));
        Window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    internal T Find<T>(string name)
        where T : Control =>
        View.FindControl<T>(name) ?? throw new InvalidOperationException($"The control {name} was not found.");

    internal Button Button(string name) => Find<Button>(name);

    internal void Click(string name)
    {
        Button(name).RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        Settle();
    }

    internal Point PointInWindow(Control control, double fractionX = 0.5, double fractionY = 0.5)
    {
        var point = control.TranslatePoint(new Point(control.Bounds.Width * fractionX, control.Bounds.Height * fractionY), Window);
        return point ?? throw new InvalidOperationException("The control is not attached to the window.");
    }

    internal void MoveMouse(Control control)
    {
        Window.MouseMove(PointInWindow(control), RawInputModifiers.None);
        Settle();
    }

    public void Dispose() => Window.Close();
}

internal static class GreeterTestSnapshots
{
    internal static GreeterSnapshot Full() => new()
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
            new GreeterSessionItem("GNOME", "Wayland"),
        ],
        SelectedSession = "Sway",
        BatteryLine = "Battery 78 % · discharging",
        ShowNetwork = true,
        NetworkIsWireless = true,
        NetworkLine = "Wi-Fi · LabNet",
        BrightnessPercent = 55,
        AudioPercent = 35,
    };
}
