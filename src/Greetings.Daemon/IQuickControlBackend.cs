// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.Core.Models;

namespace Greetings.Daemon;

internal interface IQuickControlBackend
{
    QuickStatus Read();

    QuickStatus SetBrightness(int percent);

    QuickStatus SetAudio(int percent);
}
