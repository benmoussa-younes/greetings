// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Greetings.Daemon;

internal interface IVtOwnership : IDisposable
{
    int ActiveTerminal();

    bool Activate(int number);

    bool SetGraphics();

    bool SetText();

    bool Reclaim();

    int ConsoleMode();

    void Clear();
}
