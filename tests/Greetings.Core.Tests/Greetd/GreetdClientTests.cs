// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;
using Greetings.Core.Greetd;

namespace Greetings.Core.Tests.Greetd;

public sealed class GreetdClientTests
{
    [Fact]
    public async Task The_authentication_flow_reaches_start_session()
    {
        var channel = new FakeGreetdChannel()
            .Replying("""{"type":"auth_message","auth_message_type":"secret","auth_message":"Password: "}""")
            .Replying("""{"type":"success"}""")
            .Replying("""{"type":"success"}""");
        await using var client = GreetdClient.OverChannel(channel);

        var created = await client.CreateSessionAsync("alice");
        Assert.True(created.Value.ExpectsSecret);

        var answered = await client.RespondAsync("secret-value");
        Assert.True(answered.Value.IsSuccess);

        var started = await client.StartSessionAsync(["cage", "-s", "--", "greetings"], []);
        Assert.True(started.Value.IsSuccess);

        Assert.Equal(
        [
            """{"type":"create_session","username":"alice"}""",
            """{"type":"post_auth_message_response","response":"secret-value"}""",
            """{"type":"start_session","cmd":["cage","-s","--","greetings"],"env":[]}""",
        ], channel.Written);
    }

    [Fact]
    public async Task A_rejected_password_ends_in_an_authentication_failure()
    {
        var channel = new FakeGreetdChannel()
            .Replying("""{"type":"auth_message","auth_message_type":"secret","auth_message":"Password: "}""")
            .Replying("""{"type":"error","error_type":"auth_error","description":"Authentication failed"}""");
        await using var client = GreetdClient.OverChannel(channel);

        await client.CreateSessionAsync("alice");
        var answered = await client.RespondAsync("wrong");

        Assert.True(answered.Value.IsAuthenticationFailure);
        Assert.Equal("Authentication failed", answered.Value.Message);
    }

    [Fact]
    public async Task An_unwritable_socket_stops_the_request()
    {
        var channel = new FakeGreetdChannel
        {
            WriteResult = Result<int>.Failure(new CoreError(GreetdErrorCodes.WriteFailed, "closed")),
        };
        await using var client = GreetdClient.OverChannel(channel);

        var created = await client.CreateSessionAsync("alice");

        Assert.True(created.TryGetError(out var error));
        Assert.Equal(GreetdErrorCodes.WriteFailed, error.Code);
        Assert.Equal(["""{"type":"create_session","username":"alice"}"""], channel.Written);
    }

    [Fact]
    public async Task An_unreadable_socket_stops_the_request()
    {
        var channel = new FakeGreetdChannel()
            .Failing(new CoreError(GreetdErrorCodes.ReadFailed, "closed"));
        await using var client = GreetdClient.OverChannel(channel);

        var created = await client.CreateSessionAsync("alice");

        Assert.True(created.TryGetError(out var error));
        Assert.Equal(GreetdErrorCodes.ReadFailed, error.Code);
    }

    [Fact]
    public async Task An_invalid_account_never_reaches_the_socket()
    {
        var channel = new FakeGreetdChannel();
        await using var client = GreetdClient.OverChannel(channel);

        var created = await client.CreateSessionAsync(string.Empty);

        Assert.True(created.TryGetError(out var error));
        Assert.Equal(GreetdErrorCodes.InvalidRequest, error.Code);
        Assert.Empty(channel.Written);
    }

    [Fact]
    public async Task The_cancel_request_is_sent_alone()
    {
        var channel = new FakeGreetdChannel().Replying("""{"type":"success"}""");
        await using var client = GreetdClient.OverChannel(channel);

        var cancelled = await client.CancelSessionAsync();

        Assert.True(cancelled.Value.IsSuccess);
        Assert.Equal(["""{"type":"cancel_session"}"""], channel.Written);
    }

    [Fact]
    public async Task A_disposed_client_refuses_to_write()
    {
        var channel = new FakeGreetdChannel();
        var client = GreetdClient.OverChannel(channel);
        await client.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
            await client.CreateSessionAsync("alice"));
        Assert.Empty(channel.Written);
    }
}
