// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Greetings.Core.Greetd;

public enum GreetdReplyKind
{
    Success,

    AuthMessage,

    Failure,
}

public enum GreetdAuthKind
{
    Visible,

    Secret,

    Info,

    Error,

    Unknown,
}

public sealed record GreetdReply
{
    private GreetdReply(
        GreetdReplyKind kind,
        GreetdAuthKind authKind,
        string errorType,
        string message)
    {
        Kind = kind;
        AuthKind = authKind;
        ErrorType = errorType;
        Message = message;
    }

    public static GreetdReply Success { get; } = new(GreetdReplyKind.Success, GreetdAuthKind.Unknown, string.Empty, string.Empty);

    public GreetdReplyKind Kind { get; }

    public GreetdAuthKind AuthKind { get; }

    public string ErrorType { get; }

    public string Message { get; }

    public bool IsSuccess => Kind == GreetdReplyKind.Success;

    public bool IsAuthenticationFailure => Kind == GreetdReplyKind.Failure && ErrorType == "auth_error";

    public bool ExpectsSecret => Kind == GreetdReplyKind.AuthMessage && AuthKind == GreetdAuthKind.Secret;

    public bool ExpectsEmptyResponse =>
        Kind == GreetdReplyKind.AuthMessage && (AuthKind == GreetdAuthKind.Info || AuthKind == GreetdAuthKind.Error || AuthKind == GreetdAuthKind.Unknown);

    public static GreetdReply Authentication(GreetdAuthKind kind, string message)
    {
        ArgumentNullException.ThrowIfNull(message);

        return new GreetdReply(GreetdReplyKind.AuthMessage, kind, string.Empty, message);
    }

    public static GreetdReply Failure(string errorType, string message)
    {
        ArgumentNullException.ThrowIfNull(errorType);
        ArgumentNullException.ThrowIfNull(message);

        return new GreetdReply(GreetdReplyKind.Failure, GreetdAuthKind.Unknown, errorType, message);
    }
}
