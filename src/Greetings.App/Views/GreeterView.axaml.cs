// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Core.Results;
using Greetings.App.Input;
using Greetings.Core.Branding;
using Greetings.Core.Models;

namespace Greetings.App.Views;

public partial class GreeterView : UserControl, IGreeterView, Input.IGreeterKeyboard
{
    private bool _rendering;

    private bool _sessionBrowse;

    public GreeterView()
    {
        InitializeComponent();
        DataContext = GreeterSnapshot.Empty;
        PasswordBox.KeyDown += OnPasswordKeyDown;
        PasswordBox.PointerPressed += OnPasswordPressed;
        SignInButton.Click += OnSignInClick;
        PowerButton.Click += OnPowerClick;
        BrightnessButton.Click += OnBrightnessClick;
        AudioButton.Click += OnAudioClick;
        BatteryButton.PointerEntered += OnBatteryEntered;
        BatteryButton.PointerExited += OnBatteryExited;
        NetworkButton.PointerEntered += OnNetworkEntered;
        NetworkButton.PointerExited += OnNetworkExited;
        BrightnessButton.PointerEntered += OnBrightnessEntered;
        BrightnessButton.PointerExited += OnBrightnessExited;
        AudioButton.PointerEntered += OnAudioEntered;
        AudioButton.PointerExited += OnAudioExited;
        BrightnessSlider.ValueChanged += OnBrightnessSliderChanged;
        AudioSlider.ValueChanged += OnAudioSliderChanged;
        RestartButton.Click += OnRestartClick;
        PowerOffButton.Click += OnPowerOffClick;
        ConfirmButton.Click += OnConfirmClick;
        CancelButton.Click += OnCancelClick;
        UserList.SelectionChanged += OnUserSelectionChanged;
        SessionList.SelectionChanged += OnSessionSelectionChanged;
        SessionButton.Click += OnSessionClick;
        CardBorder.PointerPressed += OnCardPressed;
        RevealButton.Click += OnRevealClick;
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
    }

    public string Password => PasswordBox.Text ?? string.Empty;

    public event Action? PasswordSubmitted;

    public event Action? PasswordChanged;

    public event Action<string>? UserSelected;

    public event Action<string>? SessionSelected;

    public event Action<string>? CommandInvoked;

    public event Action<int>? BrightnessChanged;

    public event Action<int>? AudioChanged;

    public void ApplyBranding(BrandingConfig branding, Bitmap logo, Bitmap? badge = null)
    {
        ArgumentNullException.ThrowIfNull(branding);
        ArgumentNullException.ThrowIfNull(logo);

        Resources["GreeterText"] = Brush(branding.Text);
        Resources["GreeterAccent"] = Brush(branding.Accent);
        Resources["GreeterOnAccent"] = new SolidColorBrush(Contrasting(branding.Accent));
        LogoImage.Source = logo;
        ApplyFooter(branding.Footer);
        if (badge is not null)
        {
            BadgeImage.Source = badge;
        }
    }

    public void Render(GreeterSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        var hadConfirmation = (DataContext as GreeterSnapshot)?.HasConfirmation == true;
        _rendering = true;
        try
        {
            DataContext = snapshot;
            SelectAccount(snapshot.SelectedUser);
            SelectSession(snapshot.SelectedSession);
        }
        finally
        {
            _rendering = false;
        }

        if (!snapshot.ShowSessionChoice)
        {
            SessionPopover.IsVisible = false;
        }

        if (!snapshot.ShowBrightness)
        {
            BrightnessPopover.IsVisible = false;
        }

        if (!snapshot.ShowAudio)
        {
            AudioPopover.IsVisible = false;
        }

        if (!snapshot.HasBattery)
        {
            BatteryReadout.IsVisible = false;
        }

        if (!snapshot.ShowNetwork)
        {
            NetworkReadout.IsVisible = false;
        }

        if (!snapshot.ShowBrightness)
        {
            BrightnessReadout.IsVisible = false;
        }

        if (!snapshot.ShowAudio)
        {
            AudioReadout.IsVisible = false;
        }

        if (snapshot.Busy || snapshot.HasConfirmation)
        {
            ClosePopovers();
        }

        if (!hadConfirmation && snapshot.HasConfirmation)
        {
            CancelButton.Focus();
        }
    }

    private DispatcherTimer? _busyTimer;

    private double _busyAngle;

    public void SetBusy(bool busy)
    {
        if (busy)
        {
            _busyTimer ??= CreateBusyTimer();
            _busyTimer.Start();
            SpinBusy();
            return;
        }

        _busyTimer?.Stop();
        _busyAngle = 0;
        if (BusySpinner.RenderTransform is RotateTransform rotation)
        {
            rotation.Angle = 0;
        }
    }

    internal void SetHover(string? name)
    {
        foreach (var button in new[] { SignInButton, PowerButton, BrightnessButton, AudioButton, NetworkButton, BatteryButton, RestartButton, PowerOffButton, ConfirmButton, CancelButton, SessionButton })
        {
            var hovered = button.Name == name && button.IsEffectivelyVisible;
            button.Classes.Set("hover", hovered);
            if (ReferenceEquals(button, BatteryButton))
            {
                BatteryReadout.IsVisible = hovered;
            }

            if (ReferenceEquals(button, NetworkButton))
            {
                NetworkReadout.IsVisible = hovered;
            }

            if (ReferenceEquals(button, BrightnessButton))
            {
                BrightnessReadout.IsVisible = hovered;
            }

            if (ReferenceEquals(button, AudioButton))
            {
                AudioReadout.IsVisible = hovered;
            }
        }
    }

    private void OnBatteryEntered(object? sender, PointerEventArgs e) => BatteryReadout.IsVisible = true;

    private void OnBatteryExited(object? sender, PointerEventArgs e) => BatteryReadout.IsVisible = false;

    private void OnNetworkEntered(object? sender, PointerEventArgs e) => NetworkReadout.IsVisible = true;

    private void OnNetworkExited(object? sender, PointerEventArgs e) => NetworkReadout.IsVisible = false;

    private void OnBrightnessEntered(object? sender, PointerEventArgs e) => BrightnessReadout.IsVisible = true;

    private void OnBrightnessExited(object? sender, PointerEventArgs e) => BrightnessReadout.IsVisible = false;

    private void OnAudioEntered(object? sender, PointerEventArgs e) => AudioReadout.IsVisible = true;

    private void OnAudioExited(object? sender, PointerEventArgs e) => AudioReadout.IsVisible = false;

    private DispatcherTimer CreateBusyTimer()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(32) };
        timer.Tick += (_, _) => SpinBusy();
        return timer;
    }

    private void SpinBusy()
    {
        _busyAngle = (_busyAngle + 30) % 360;
        if (BusySpinner.RenderTransform is RotateTransform rotation)
        {
            rotation.Angle = _busyAngle;
        }
    }

    public void ShowError(CoreError error) => ArgumentNullException.ThrowIfNull(error);

    public void ClearPassword()
    {
        PasswordBox.Text = string.Empty;
        SetReveal(false);
    }

    private void ApplyFooter(string footer)
    {
        var separator = footer.IndexOf(" - ", StringComparison.Ordinal);
        if (separator > 0)
        {
            EditionText.Text = footer[..separator];
            EditionDetailText.Text = footer[(separator + 1)..];
            return;
        }

        EditionText.Text = footer;
        EditionDetailText.Text = string.Empty;
    }

    private void OnRevealClick(object? sender, RoutedEventArgs e)
    {
        ClosePopovers();
        SetReveal(PasswordBox.PasswordChar != '\0');
        FocusPassword();
    }

    private void SetReveal(bool reveal)
    {
        PasswordBox.PasswordChar = reveal ? '\0' : '●';
        RevealButton.Content = reveal ? "Hide" : "Show";
    }

    public void SetCapsLock(bool enabled) => CapsLockText.IsVisible = enabled;

    public void FocusPassword() => PasswordBox.Focus();

    internal event Action? HandoverStarted;

    internal event Action? HandoverReset;

    public async Task FadeOutAsync(TimeSpan duration, CancellationToken cancellationToken = default)
    {
        HandoverStarted?.Invoke();
        var total = Math.Max(0, duration.TotalMilliseconds);
        if (total <= 0.0)
        {
            HandoverContent.Opacity = 0;
            return;
        }

        var steps = Math.Max(1, (int)Math.Ceiling(total / 16.0));
        var stepDelay = TimeSpan.FromMilliseconds(total / steps);
        for (var step = 1; step <= steps; step++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            HandoverContent.Opacity = 1 - ((double)step / steps);
            await Task.Delay(stepDelay, cancellationToken).ConfigureAwait(true);
        }

        HandoverContent.Opacity = 0;
        await Task.Delay(TimeSpan.FromMilliseconds(32), cancellationToken).ConfigureAwait(true);
    }

    public void ResetHandover()
    {
        HandoverReset?.Invoke();
        HandoverContent.Opacity = 1;
        ClosePopovers();
        SetReveal(false);
    }

    public void Type(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        PasswordBox.Text = (PasswordBox.Text ?? string.Empty) + text;
        PasswordBox.CaretIndex = PasswordBox.Text.Length;
        PasswordChanged?.Invoke();
    }

    public void Backspace()
    {
        var text = PasswordBox.Text ?? string.Empty;
        if (text.Length == 0)
        {
            return;
        }

        var boundary = LastTextElement(text);
        PasswordBox.Text = text[..boundary];
        PasswordBox.CaretIndex = PasswordBox.Text.Length;
    }

    private static int LastTextElement(string text)
    {
        var elements = StringInfo.GetTextElementEnumerator(text);
        var start = 0;
        while (elements.MoveNext())
        {
            start = elements.ElementIndex;
        }

        return start;
    }

    public void Submit()
    {
        if ((DataContext as GreeterSnapshot)?.HasConfirmation == true)
        {
            CommandInvoked?.Invoke(GreeterCommandIds.Cancel);
            return;
        }

        if (SessionPopover.IsVisible)
        {
            ClosePopovers();
            PasswordBox.Focus();
            return;
        }

        if (BrightnessPopover.IsVisible || AudioPopover.IsVisible)
        {
            ClosePopovers();
            PasswordBox.Focus();
            return;
        }

        if (PowerPopover.IsVisible)
        {
            if (RestartButton.IsFocused)
            {
                ClosePopovers();
                CommandInvoked?.Invoke(GreeterCommandIds.Reboot);
            }
            else if (PowerOffButton.IsFocused)
            {
                ClosePopovers();
                CommandInvoked?.Invoke(GreeterCommandIds.PowerOff);
            }
            else
            {
                ClosePopovers();
            }

            return;
        }

        var snapshot = DataContext as GreeterSnapshot;
        if (SessionButton.IsFocused && snapshot?.ShowSessionChoice == true)
        {
            OnSessionClick(SessionButton, new RoutedEventArgs());
            return;
        }

        if (BrightnessButton.IsFocused && snapshot?.ShowBrightness == true)
        {
            OnBrightnessClick(BrightnessButton, new RoutedEventArgs());
            return;
        }

        if (AudioButton.IsFocused && snapshot?.ShowAudio == true)
        {
            OnAudioClick(AudioButton, new RoutedEventArgs());
            return;
        }

        if (PowerButton.IsFocused)
        {
            OnPowerClick(PowerButton, new RoutedEventArgs());
            return;
        }

        if (SignInButton.IsFocused)
        {
            CommandInvoked?.Invoke(GreeterCommandIds.Authenticate);
            return;
        }

        PasswordSubmitted?.Invoke();
    }

    public void Navigate(GreeterKey key)
    {
        var snapshot = DataContext as GreeterSnapshot;
        switch (key)
        {
            case GreeterKey.Tab:
                CycleFocus(1);
                break;
            case GreeterKey.BackTab:
                CycleFocus(-1);
                break;
            case GreeterKey.Left or GreeterKey.Right when BrightnessPopover.IsVisible:
                AdjustLevel(brightness: true, key == GreeterKey.Left ? -5 : 5);
                break;
            case GreeterKey.Left or GreeterKey.Right when AudioPopover.IsVisible:
                AdjustLevel(brightness: false, key == GreeterKey.Left ? -5 : 5);
                break;
            case GreeterKey.Up or GreeterKey.Down when BrightnessPopover.IsVisible || AudioPopover.IsVisible:
                break;
            case GreeterKey.Up or GreeterKey.Down when PowerPopover.IsVisible:
                if (!RestartButton.IsFocused && !PowerOffButton.IsFocused)
                {
                    (key == GreeterKey.Down ? RestartButton : PowerOffButton).Focus();
                }
                else
                {
                    (RestartButton.IsFocused ? PowerOffButton : RestartButton).Focus();
                }

                break;
            case GreeterKey.Up or GreeterKey.Down when SessionPopover.IsVisible && snapshot is not null && snapshot.ShowSessionChoice:
                MoveSessionSelection(key == GreeterKey.Up ? -1 : 1);
                break;
            case GreeterKey.Up or GreeterKey.Down when snapshot is not null && snapshot.Users.Count > 1:
                var users = snapshot.Users;
                var current = Array.FindIndex(users.ToArray(), user => user.Name == snapshot.SelectedUser);
                current = current < 0 ? 0 : current;
                var step = key == GreeterKey.Up ? -1 : 1;
                var next = (current + step + users.Count) % users.Count;
                if (users[next].Name != snapshot.SelectedUser)
                {
                    UserSelected?.Invoke(users[next].Name);
                }

                break;
            case GreeterKey.Left or GreeterKey.Right when snapshot is not null && snapshot.ShowSessionChoice:
                var sessions = snapshot.Sessions;
                var currentSession = Array.FindIndex(sessions.ToArray(), session => session.Name == snapshot.SelectedSession);
                currentSession = currentSession < 0 ? 0 : currentSession;
                var sessionStep = key == GreeterKey.Left ? -1 : 1;
                var nextSession = (currentSession + sessionStep + sessions.Count) % sessions.Count;
                if (sessions[nextSession].Name != snapshot.SelectedSession)
                {
                    SessionSelected?.Invoke(sessions[nextSession].Name);
                }

                break;
            case GreeterKey.Escape:
                if (snapshot?.HasConfirmation == true)
                {
                    CommandInvoked?.Invoke(GreeterCommandIds.Cancel);
                }
                else if (SessionPopover.IsVisible || PowerPopover.IsVisible || BrightnessPopover.IsVisible || AudioPopover.IsVisible)
                {
                    ClosePopovers();
                    PasswordBox.Focus();
                }
                else
                {
                    ClearPassword();
                }

                break;
        }
    }

    private void CycleFocus(int step)
    {
        ClosePopovers();
        var snapshot = DataContext as GreeterSnapshot;
        var targets = new List<Control> { PasswordBox };
        if (snapshot?.ShowUserRail == true)
        {
            targets.Add(UserList);
        }

        if (snapshot?.ShowSessionChoice == true)
        {
            targets.Add(SessionButton);
        }

        if (snapshot?.ShowBrightness == true)
        {
            targets.Add(BrightnessButton);
        }

        if (snapshot?.ShowAudio == true)
        {
            targets.Add(AudioButton);
        }

        targets.Add(PowerButton);
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        var index = -1;
        for (var candidate = 0; candidate < targets.Count; candidate++)
        {
            if (Contains(targets[candidate], focused))
            {
                index = candidate;
                break;
            }
        }

        var next = index < 0 ? (step > 0 ? 0 : targets.Count - 1) : (index + step + targets.Count) % targets.Count;
        targets[next].Focus();
    }

    private static bool Contains(Control target, IInputElement? focused)
    {
        if (ReferenceEquals(target, focused))
        {
            return true;
        }

        if (focused is not Visual visual)
        {
            return false;
        }

        for (var current = visual; current is not null; current = current.GetVisualParent())
        {
            if (ReferenceEquals(current, target))
            {
                return true;
            }
        }

        return false;
    }

    private void MoveSessionSelection(int step)
    {
        var snapshot = DataContext as GreeterSnapshot;
        if (snapshot is null || snapshot.Sessions.Count == 0)
        {
            return;
        }

        var sessions = snapshot.Sessions;
        var current = 0;
        for (var index = 0; index < sessions.Count; index++)
        {
            if (sessions[index].Name == snapshot.SelectedSession)
            {
                current = index;
                break;
            }
        }

        var next = (current + step + sessions.Count) % sessions.Count;
        if (next == current)
        {
            return;
        }

        _sessionBrowse = true;
        try
        {
            SessionList.SelectedIndex = next;
        }
        finally
        {
            _sessionBrowse = false;
        }
    }

    private void ClosePopovers()
    {
        SessionPopover.IsVisible = false;
        PowerPopover.IsVisible = false;
        BrightnessPopover.IsVisible = false;
        AudioPopover.IsVisible = false;
    }

    private static SolidColorBrush Brush(BrandingColor color) =>
        new(Color.FromArgb(color.Alpha, color.Red, color.Green, color.Blue));

    private static Color Contrasting(BrandingColor color)
    {
        var luminance = (0.2126 * color.Red) + (0.7152 * color.Green) + (0.0722 * color.Blue);
        return luminance > 140 ? Color.FromRgb(0x02, 0x0D, 0x09) : Color.FromRgb(0xFF, 0xFF, 0xFF);
    }

    private void SelectAccount(string? name)
    {
        var index = IndexOf<GreeterUserItem>(UserList, name, static user => user.Name);
        if (index < 0 && UserList.ItemCount > 0)
        {
            index = 0;
        }

        if (UserList.SelectedIndex != index)
        {
            UserList.SelectedIndex = index;
        }
    }

    private void SelectSession(string? name)
    {
        var index = IndexOf<GreeterSessionItem>(SessionList, name, static session => session.Name);
        if (index < 0 && SessionList.ItemCount > 0)
        {
            index = 0;
        }

        if (SessionList.SelectedIndex != index)
        {
            SessionList.SelectedIndex = index;
        }
    }

    private static int IndexOf<T>(ItemsControl list, string? name, Func<T, string> nameOf)
        where T : class
    {
        if (name is null)
        {
            return -1;
        }

        var items = list.ItemsSource?.OfType<T>().ToArray() ?? [];
        return Array.FindIndex(items, item => nameOf(item) == name);
    }

    private void OnCardPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!PasswordBox.IsFocused)
        {
            PasswordBox.Focus();
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Tab:
                Navigate((e.KeyModifiers & KeyModifiers.Shift) != 0 ? GreeterKey.BackTab : GreeterKey.Tab);
                e.Handled = true;
                break;
            case Key.Escape:
                Navigate(GreeterKey.Escape);
                e.Handled = true;
                break;
            case Key.Enter when e.Source is not TextBox:
                Submit();
                e.Handled = true;
                break;
            case Key.Up:
                Navigate(GreeterKey.Up);
                e.Handled = true;
                break;
            case Key.Down:
                Navigate(GreeterKey.Down);
                e.Handled = true;
                break;
            case Key.Left:
                Navigate(GreeterKey.Left);
                e.Handled = true;
                break;
            case Key.Right:
                Navigate(GreeterKey.Right);
                e.Handled = true;
                break;
        }
    }

    public void DismissPopovers()
    {
        ClosePopovers();
        PasswordBox.Focus();
    }

    private void OnPasswordKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        e.Handled = true;
        Submit();
    }

    private void OnSignInClick(object? sender, RoutedEventArgs e)
    {
        ClosePopovers();
        CommandInvoked?.Invoke(GreeterCommandIds.Authenticate);
    }

    private void OnPowerClick(object? sender, RoutedEventArgs e)
    {
        if (PowerPopover.IsVisible)
        {
            PowerPopover.IsVisible = false;
            return;
        }

        ClosePopovers();
        PowerPopover.IsVisible = true;
    }

    private void OnBrightnessClick(object? sender, RoutedEventArgs e)
    {
        if (BrightnessButton.IsEffectivelyVisible && !BrightnessPopover.IsVisible)
        {
            ClosePopovers();
            BrightnessPopover.IsVisible = true;
            return;
        }

        BrightnessPopover.IsVisible = false;
    }

    private void OnAudioClick(object? sender, RoutedEventArgs e)
    {
        if (AudioButton.IsEffectivelyVisible && !AudioPopover.IsVisible)
        {
            ClosePopovers();
            AudioPopover.IsVisible = true;
            return;
        }

        AudioPopover.IsVisible = false;
    }

    private void OnBrightnessSliderChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (_rendering)
        {
            return;
        }

        var percent = Math.Clamp((int)Math.Round(e.NewValue), 0, 100);
        if ((DataContext as GreeterSnapshot)?.BrightnessPercent == percent)
        {
            return;
        }

        BrightnessChanged?.Invoke(percent);
    }

    private void OnAudioSliderChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (_rendering)
        {
            return;
        }

        var percent = Math.Clamp((int)Math.Round(e.NewValue), 0, 100);
        if ((DataContext as GreeterSnapshot)?.AudioPercent == percent)
        {
            return;
        }

        AudioChanged?.Invoke(percent);
    }

    private void AdjustLevel(bool brightness, int delta)
    {
        var snapshot = DataContext as GreeterSnapshot;
        var current = brightness ? snapshot?.BrightnessPercent : snapshot?.AudioPercent;
        if (current is null)
        {
            return;
        }

        var minimum = brightness ? QuickStatus.MinimumBrightnessPercent : 0;
        var next = Math.Clamp(current.Value + delta, minimum, 100);
        if (next == current)
        {
            return;
        }

        if (brightness)
        {
            BrightnessChanged?.Invoke(next);
        }
        else
        {
            AudioChanged?.Invoke(next);
        }
    }

    private void OnRestartClick(object? sender, RoutedEventArgs e)
    {
        ClosePopovers();
        CommandInvoked?.Invoke(GreeterCommandIds.Reboot);
    }

    private void OnPowerOffClick(object? sender, RoutedEventArgs e)
    {
        ClosePopovers();
        CommandInvoked?.Invoke(GreeterCommandIds.PowerOff);
    }

    private void OnPasswordPressed(object? sender, PointerPressedEventArgs e) => DismissPopovers();

    private void OnConfirmClick(object? sender, RoutedEventArgs e) =>
        CommandInvoked?.Invoke(GreeterCommandIds.Confirm);

    private void OnCancelClick(object? sender, RoutedEventArgs e) =>
        CommandInvoked?.Invoke(GreeterCommandIds.Cancel);

    private void OnUserSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_rendering || UserList.SelectedItem is not GreeterUserItem user)
        {
            return;
        }

        ClosePopovers();
        UserSelected?.Invoke(user.Name);
    }

    private void OnSessionClick(object? sender, RoutedEventArgs e)
    {
        if (SessionButton.IsEffectivelyVisible && !SessionPopover.IsVisible)
        {
            ClosePopovers();
            SessionPopover.IsVisible = true;
            PlaceSessionPopover();
            return;
        }

        SessionPopover.IsVisible = false;
    }

    private void PlaceSessionPopover()
    {
        SessionPopover.Margin = new Thickness(0);
        SessionPopover.InvalidateMeasure();
        SessionPopover.UpdateLayout();
        var top = SessionButton.TranslatePoint(new Point(0, 0), this);
        var bottom = SessionButton.TranslatePoint(new Point(0, SessionButton.Bounds.Height), this);
        if (top is null || bottom is null)
        {
            return;
        }

        var height = SessionPopover.Bounds.Height > 0
            ? SessionPopover.Bounds.Height
            : SessionPopover.DesiredSize.Height;
        var y = bottom.Value.Y + 8;
        if (y + height > Bounds.Height - 16)
        {
            y = Math.Max(16, top.Value.Y - height - 8);
        }

        SessionPopover.Margin = new Thickness(0, y, 0, 0);
    }

    private void OnSessionSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_rendering || SessionList.SelectedItem is not GreeterSessionItem session)
        {
            return;
        }

        if (!_sessionBrowse)
        {
            SessionPopover.IsVisible = false;
        }

        SessionSelected?.Invoke(session.Name);
    }
}
