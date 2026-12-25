// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;

namespace Greetings.App.Input;

internal interface IPointerSink
{
    void MoveCursor(Point delta);

    void MoveByFraction(double horizontal, double vertical);

    void Click();

    void PointerDown();

    void PointerUp();
}
