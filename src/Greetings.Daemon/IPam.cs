// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;

namespace Greetings.Daemon;

internal interface IPamAuthenticator
{
    Result<IPamSession> Authenticate(string user, string secret);
}

internal interface IPamSession : IDisposable
{
    IReadOnlyList<string> Environment { get; }

    Result<bool> Open(string terminal);

    Result<bool> Close();
}
