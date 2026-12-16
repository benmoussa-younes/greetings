// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.Core.Greetd;

namespace Greetings.Daemon.Tests;

public sealed class GreeterSessionTests
{
    [Fact]
    public void A_created_session_asks_for_the_secret_and_spawns_a_worker()
    {
        var session = new GreeterSession();
        var factory = new FakeWorkerFactory();

        var reply = GreetdProtocol.Decode(session.Handle(Create("alice"), factory).Value).Value;

        Assert.Equal(GreetdReplyKind.AuthMessage, reply.Kind);
        Assert.Equal("alice", session.User);
        Assert.Equal(1, factory.Created);
        Assert.Equal("alice", factory.Last!.User);
    }

    [Fact]
    public void A_right_secret_is_sent_to_the_worker_and_start_is_allowed()
    {
        var session = new GreeterSession();
        var factory = new FakeWorkerFactory();

        session.Handle(Create("alice"), factory);
        var answered = GreetdProtocol.Decode(session.Handle(Answer("secret-value"), factory).Value).Value;
        var started = GreetdProtocol.Decode(session.Handle(Start(), factory).Value).Value;

        Assert.True(answered.IsSuccess);
        Assert.True(started.IsSuccess);
        Assert.True(session.IsStarted);
        Assert.Equal(("alice", "secret-value"), factory.Last!.Attempt);
    }

    [Fact]
    public void A_refused_secret_answers_an_authentication_error_and_start_refuses()
    {
        var session = new GreeterSession();
        var factory = new FakeWorkerFactory();
        session.Handle(Create("alice"), factory);
        factory.Last!.AuthenticationFailure = "Authentication failure";

        var refused = GreetdProtocol.Decode(session.Handle(Answer("wrong"), factory).Value).Value;
        var started = GreetdProtocol.Decode(session.Handle(Start(), factory).Value).Value;

        Assert.True(refused.IsAuthenticationFailure);
        Assert.Equal("Authentication failure", refused.Message);
        Assert.False(started.IsSuccess);
    }

    [Fact]
    public void A_cancel_closes_the_worker()
    {
        var session = new GreeterSession();
        var factory = new FakeWorkerFactory();
        session.Handle(Create("alice"), factory);
        session.Handle(Answer("secret"), factory);

        session.Handle(GreetdRequest.Empty(GreetdRequestKind.CancelSession), factory);

        Assert.True(factory.Last!.Cancelled);
        Assert.False(session.IsStarted);
    }

    [Fact]
    public void A_worker_that_cannot_be_spawned_answers_an_error()
    {
        var session = new GreeterSession();
        var factory = new FakeWorkerFactory { Failure = "no worker" };

        var reply = GreetdProtocol.Decode(session.Handle(Create("alice"), factory).Value).Value;

        Assert.Equal(GreetdReplyKind.Failure, reply.Kind);
        Assert.False(reply.IsAuthenticationFailure);
    }

    [Fact]
    public void A_failed_create_after_authentication_clears_the_previous_session()
    {
        var session = new GreeterSession();
        var factory = new FakeWorkerFactory();
        session.Handle(Create("alice"), factory);
        session.Handle(Answer("secret-value"), factory);
        factory.Failure = "no worker";

        var failed = GreetdProtocol.Decode(session.Handle(Create("bob"), factory).Value).Value;
        var started = GreetdProtocol.Decode(session.Handle(Start(), factory).Value).Value;

        Assert.Equal(GreetdReplyKind.Failure, failed.Kind);
        Assert.False(started.IsSuccess);
        Assert.Equal(string.Empty, session.User);
        Assert.False(session.IsStarted);
    }

    [Fact]
    public void An_unknown_request_answers_an_error()
    {
        var reply = GreetdProtocol.Decode(new GreeterSession().Handle(GreetdRequest.Empty(GreetdRequestKind.Unknown), new FakeWorkerFactory()).Value).Value;

        Assert.Equal(GreetdReplyKind.Failure, reply.Kind);
    }

    private static GreetdRequest Create(string user) => new(GreetdRequestKind.CreateSession, user, string.Empty, [], []);

    private static GreetdRequest Answer(string secret) => new(GreetdRequestKind.AuthResponse, string.Empty, secret, [], []);

    private static GreetdRequest Start() => new(GreetdRequestKind.StartSession, string.Empty, string.Empty, ["gnome-session"], []);
}
