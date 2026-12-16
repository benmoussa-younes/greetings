// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.Core.Greetd;

namespace Greetings.Core.Tests.Greetd;

public sealed class GreetdIntegrationTests
{
    private const string SecretPrompt =
        """{"type":"auth_message","auth_message_type":"secret","auth_message":"Password: "}""";

    private const string Accepted = """{"type":"success"}""";

    [Fact]
    public async Task The_authentication_then_start_session_completes_over_a_unix_socket()
    {
        await using var server = FakeGreetdServer.Start([SecretPrompt, Accepted, Accepted]);
        var connected = await GreetdClient.ConnectAsync(server.SocketPath);
        Assert.True(connected.IsSuccess);
        await using var client = connected.Value;

        var created = await client.CreateSessionAsync("alice");
        Assert.True(created.Value.ExpectsSecret);

        var answered = await client.RespondAsync("secret-value");
        Assert.True(answered.Value.IsSuccess);

        var started = await client.StartSessionAsync(["cage", "-s", "--", "greetings"], []);
        Assert.True(started.Value.IsSuccess);

        await server.Served;
        Assert.Equal(
        [
            """{"type":"create_session","username":"alice"}""",
            """{"type":"post_auth_message_response","response":"secret-value"}""",
            """{"type":"start_session","cmd":["cage","-s","--","greetings"],"env":[]}""",
        ], server.Received);
    }

    [Fact]
    public async Task A_wrong_password_ends_in_an_authentication_failure_over_a_unix_socket()
    {
        await using var server = FakeGreetdServer.Start(
        [
            SecretPrompt,
            """{"type":"error","error_type":"auth_error","description":"Authentication failed"}""",
        ]);
        var connected = await GreetdClient.ConnectAsync(server.SocketPath);
        Assert.True(connected.IsSuccess);
        await using var client = connected.Value;

        await client.CreateSessionAsync("alice");
        var answered = await client.RespondAsync("wrong");

        Assert.True(answered.Value.IsAuthenticationFailure);
        Assert.Equal("Authentication failed", answered.Value.Message);
    }

    [Fact]
    public async Task A_missing_socket_is_a_named_connect_failure()
    {
        var missing = Path.Combine(Path.GetTempPath(), $"absent-{Guid.NewGuid():N}.sock");

        var connected = await GreetdClient.ConnectAsync(missing);

        Assert.True(connected.TryGetError(out var error));
        Assert.Equal(GreetdErrorCodes.ConnectFailed, error.Code);
    }

    [Fact]
    public async Task A_cancel_closes_a_pending_authentication()
    {
        await using var server = FakeGreetdServer.Start([SecretPrompt, Accepted]);
        var connected = await GreetdClient.ConnectAsync(server.SocketPath);
        await using var client = connected.Value;

        await client.CreateSessionAsync("alice");
        var cancelled = await client.CancelSessionAsync();

        Assert.True(cancelled.Value.IsSuccess);
        await server.Served;
        Assert.Equal("""{"type":"cancel_session"}""", server.Received[1]);
    }
}
