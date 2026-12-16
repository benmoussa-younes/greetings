// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Greetings.Core.Adapters;

public static class StateErrorCodes
{
    public const string InvalidUser = "state.invalid_user";

    public const string InvalidSession = "state.invalid_session";

    public const string ReadFailed = "state.read_failed";

    public const string WriteFailed = "state.write_failed";
}
