// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;

namespace Greetings.Core.Adapters;

public interface ILastSessionStore
{
    Result<string> Read(string userName);

    Result<string> Write(string userName, string sessionName);
}
