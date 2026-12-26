// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Core.Diagnostics;
using Greetings.App.Branding;
using Greetings.App.Input;
using Greetings.App.Presenters;
using Greetings.App.Views;

namespace Greetings.App;

internal sealed class DrmGreeter : IDisposable, IPointerSink
{
    private readonly Bitmap _background;
    private readonly Bitmap _logo;
    private readonly Bitmap _badge;
    private readonly Polygon _arrow;
    private Point _cursor;
    private bool _placed;
    private string _hover = string.Empty;
    private Slider? _draggingSlider;
    private int _started;

    internal DrmGreeter(CompositionRoot root, Action<Exception>? report)
    {
        ArgumentNullException.ThrowIfNull(root);

        var branding = root.LoadBranding();
        _background = BrandingAssets.LoadBackground(branding).Image;
        _logo = BrandingAssets.LoadLogo(branding).Image;
        _badge = BrandingAssets.LoadBadge(branding).Image;

        View = new GreeterView();
        View.ApplyBranding(branding, _logo, _badge);

        Presenter = root.CreatePresenter(View, report);
        var (pointer, arrow) = Pointer();
        _arrow = arrow;
        View.HandoverStarted += () => pointer.IsVisible = false;
        View.HandoverReset += () => pointer.IsVisible = true;
        Root = new Panel
        {
            Background = new ImageBrush(_background) { Stretch = Stretch.UniformToFill },
            Children = { View, pointer },
        };
        Root.SizeChanged += (_, _) => Center();
    }

    internal Panel Root { get; }

    internal GreeterView View { get; }

    internal Point Cursor
    {
        get
        {
            Center();
            return _cursor;
        }
    }

    private void Center()
    {
        if (_placed || Root.Bounds.Width <= 0 || Root.Bounds.Height <= 0)
        {
            return;
        }

        _placed = true;
        Place(new Point(
            Math.Floor((Root.Bounds.Width - 1) / 2),
            Math.Floor((Root.Bounds.Height - 1) / 2)));
    }

    private void Place(Point position)
    {
        _cursor = position;
        Canvas.SetLeft(_arrow, _cursor.X);
        Canvas.SetTop(_arrow, _cursor.Y);
    }

    public void MoveCursor(Point delta)
    {
        Center();
        Place(new Point(
            Clamp(_cursor.X + delta.X, Root.Bounds.Width),
            Clamp(_cursor.Y + delta.Y, Root.Bounds.Height)));
        if (_draggingSlider is { } dragging)
        {
            if (dragging.IsEffectivelyVisible)
            {
                SetSliderFromCursor(dragging);
            }
            else
            {
                _draggingSlider = null;
            }
        }

        var hovered = View.InputHitTest(_cursor) as Control;
        var name = (hovered as Button ?? hovered?.FindAncestorOfType<Button>())?.Name ?? "none";
        if (name != _hover)
        {
            _hover = name;
            View.SetHover(name == "none" ? null : name);
        }
    }

    public void MoveByFraction(double horizontal, double vertical) =>
        MoveCursor(new Point(horizontal * Root.Bounds.Width * PointerGain, vertical * Root.Bounds.Height * PointerGain));

    public void PointerDown()
    {
        Center();
        var hit = View.InputHitTest(_cursor) as Control;
        var slider = hit as Slider ?? hit?.FindAncestorOfType<Slider>();
        if (slider is { IsEnabled: true } && slider.Bounds.Width > 0)
        {
            _draggingSlider = slider;
            SetSliderFromCursor(slider);
            return;
        }

        Click();
    }

    public void PointerUp() => _draggingSlider = null;

    public void Click()
    {
        Center();
        var hit = View.InputHitTest(_cursor) as Control;
        var slider = hit as Slider ?? hit?.FindAncestorOfType<Slider>();
        if (slider is { IsEnabled: true } && slider.Bounds.Width > 0)
        {
            SetSliderFromCursor(slider);
            return;
        }

        var button = hit as Button ?? hit?.FindAncestorOfType<Button>();
        var item = hit as ListBoxItem ?? hit?.FindAncestorOfType<ListBoxItem>();
        if (button is not null)
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        else if (item?.FindAncestorOfType<ListBox>() is { IsEnabled: true } list && item.DataContext is { } data)
        {
            list.SelectedItem = data;
        }
        else
        {
            View.DismissPopovers();
        }
    }

    private void SetSliderFromCursor(Slider slider)
    {
        var local = View.TranslatePoint(_cursor, slider);
        if (local is not { } point)
        {
            return;
        }

        var fraction = Math.Clamp(point.X / slider.Bounds.Width, 0, 1);
        var value = slider.Minimum + (fraction * (slider.Maximum - slider.Minimum));
        if (Math.Abs(slider.Value - value) > 0.01)
        {
            slider.Value = value;
        }
    }

    private const double PointerGain = 1.6;

    private static double Clamp(double value, double limit) =>
        limit <= 0 ? Math.Max(value, 0) : Math.Clamp(value, 0, limit - 1);

    private static (Canvas Layer, Polygon Arrow) Pointer()
    {
        var arrow = new Polygon
        {
            Points = [new Point(0, 0), new Point(0, 18), new Point(4, 14), new Point(7, 21), new Point(10, 20), new Point(7, 13), new Point(12, 12)],
            Fill = Brushes.White,
            Stroke = Brushes.Black,
            StrokeThickness = 1,
        };

        return (new Canvas { IsHitTestVisible = false, Children = { arrow } }, arrow);
    }

    internal GreeterPresenter Presenter { get; }

    internal async Task StartAsync()
    {
        if (Interlocked.Exchange(ref _started, 1) != 0)
        {
            return;
        }

        await Presenter.InitializeAsync().ConfigureAwait(true);
        await Presenter.ActivateAsync().ConfigureAwait(true);
        Console.Error.WriteLine($"greetings: ready elapsed_ms={Program.ElapsedMilliseconds}");
        Program.Host?.Logger.Log(LogLevel.Information, $"greeter ready after {Program.ElapsedMilliseconds} ms");
    }

    internal void Resume()
    {
        _ = Presenter.ResumeAsync();
        if (TopLevel.GetTopLevel(Root) is { } top)
        {
            top.RequestAnimationFrame(_ => Program.SendFramePresented());
        }
    }

    public void Dispose()
    {
        _background.Dispose();
        _logo.Dispose();
        _badge.Dispose();
    }
}
