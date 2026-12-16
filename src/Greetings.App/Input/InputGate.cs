// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Greetings.App.Input;

internal sealed class InputGate
{
    private long _resumeAt;

    internal long ResumeAt
    {
        get => Interlocked.Read(ref _resumeAt);
        set => Interlocked.Exchange(ref _resumeAt, value);
    }

    internal bool Accepts(long eventMilliseconds) => eventMilliseconds >= Interlocked.Read(ref _resumeAt);
}
