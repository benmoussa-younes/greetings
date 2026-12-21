// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;

namespace Greetings.Daemon;

internal interface IWorkerSession : IDisposable
{
    Result<bool> Authenticate(string secret);

    Result<bool> Prepare(string terminal);

    Result<bool> Start(string terminal, IReadOnlyList<string> command, IReadOnlyList<string> environment);

    int WaitForExit();

    void Cancel();
}

internal interface IWorkerSessionFactory
{
    Result<IWorkerSession> Create(string user);
}
