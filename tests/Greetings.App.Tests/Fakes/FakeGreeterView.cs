// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;
using Greetings.App.Views;

namespace Greetings.App.Tests.Fakes;

internal sealed class FakeGreeterView : IGreeterView
{
    private readonly object _gate = new();

    private readonly List<GreeterSnapshot> _snapshots = [];

    internal IReadOnlyList<GreeterSnapshot> Snapshots
    {
        get
        {
            lock (_gate)
            {
                return _snapshots.ToArray();
            }
        }
    }

    internal List<CoreError> Errors { get; } = [];

    internal bool Busy { get; private set; }

    internal int ClearCount { get; private set; }

    internal int FocusCount { get; private set; }

    internal int FadeCount { get; private set; }

    internal int ResetHandoverCount { get; private set; }

    internal GreeterSnapshot Last
    {
        get
        {
            lock (_gate)
            {
                return _snapshots[^1];
            }
        }
    }

    public string Password { get; set; } = string.Empty;

    public event Action? PasswordSubmitted;

    public event Action? PasswordChanged;

    public event Action<string>? UserSelected;

    public event Action<string>? SessionSelected;

    public event Action<string>? CommandInvoked;

    public event Action<int>? BrightnessChanged;

    public event Action<int>? AudioChanged;

    public void SetBusy(bool busy) => Busy = busy;

    public void ShowError(CoreError error) => Errors.Add(error);

    public void Render(GreeterSnapshot snapshot)
    {
        lock (_gate)
        {
            _snapshots.Add(snapshot);
        }
    }

    public void ClearPassword()
    {
        ClearCount += 1;
        Password = string.Empty;
    }

    public void FocusPassword() => FocusCount += 1;

    public Task FadeOutAsync(TimeSpan duration, CancellationToken cancellationToken = default)
    {
        FadeCount += 1;
        return Task.CompletedTask;
    }

    public void ResetHandover() => ResetHandoverCount += 1;

    internal void Submit() => PasswordSubmitted?.Invoke();

    internal void Type() => PasswordChanged?.Invoke();

    internal void ChooseUser(string name) => UserSelected?.Invoke(name);

    internal void ChooseSession(string name) => SessionSelected?.Invoke(name);

    internal void Invoke(string command) => CommandInvoked?.Invoke(command);

    internal void ChangeBrightness(int percent) => BrightnessChanged?.Invoke(percent);

    internal void ChangeAudio(int percent) => AudioChanged?.Invoke(percent);
}
