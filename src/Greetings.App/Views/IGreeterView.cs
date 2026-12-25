// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Mvp.Views;

namespace Greetings.App.Views;

public interface IGreeterView : IView
{
    string Password { get; }

    event Action? PasswordSubmitted;

    event Action? PasswordChanged;

    event Action<string>? UserSelected;

    event Action<string>? SessionSelected;

    event Action<string>? CommandInvoked;

    event Action<int>? BrightnessChanged;

    event Action<int>? AudioChanged;

    void Render(GreeterSnapshot snapshot);

    void ClearPassword();

    void FocusPassword();

    Task FadeOutAsync(TimeSpan duration, CancellationToken cancellationToken = default);

    void ResetHandover();
}
