// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Greetings.Core.Greetd;

public static class GreetdErrorCodes
{
    public const string ConnectFailed = "greetd.connect_failed";

    public const string WriteFailed = "greetd.write_failed";

    public const string ReadFailed = "greetd.read_failed";

    public const string MalformedMessage = "greetd.malformed_message";

    public const string UnexpectedMessage = "greetd.unexpected_message";

    public const string InvalidRequest = "greetd.invalid_request";

    public const string MessageTooLarge = "greetd.message_too_large";

    public const string AuthenticationFailed = "greetd.authentication_failed";

    public const string SessionFailed = "greetd.session_failed";
}
