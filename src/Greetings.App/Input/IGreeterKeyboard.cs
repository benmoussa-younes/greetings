// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Greetings.App.Input;

public enum GreeterKey
{
    Up,
    Down,
    Left,
    Right,
    Tab,
    BackTab,
    Escape,
}

public interface IGreeterKeyboard
{
    void Type(string text);

    void Backspace();

    void Submit();

    void Navigate(GreeterKey key);

    void SetCapsLock(bool enabled);
}
