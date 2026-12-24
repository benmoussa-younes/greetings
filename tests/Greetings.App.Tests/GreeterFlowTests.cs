// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.App.Presenters;
using Greetings.App.Tests.Fakes;
using Greetings.Core.Adapters;
using Greetings.Core.Branding;
using Greetings.Core.Greetd;
using Greetings.Core.Models;
using Greetings.Core.Tests.Greetd;

namespace Greetings.App.Tests;

public sealed class GreeterFlowTests
{
    private const string SecretPrompt =
        """{"type":"auth_message","auth_message_type":"secret","auth_message":"Password: "}""";

    private const string Accepted = """{"type":"success"}""";

    private const string Rejected = """{"type":"error","error_type":"auth_error","description":"Authentication failed"}""";

    [Fact]
    public async Task A_socket_authentication_starts_the_session_and_asks_to_close()
    {
        await using var server = FakeGreetdServer.Start([SecretPrompt, Accepted, Accepted]);
        var harness = Build(server.SocketPath);
        var started = false;
        harness.Presenter.SessionStarted += () => started = true;
        await harness.Presenter.InitializeAsync();
        harness.View.Password = "secret-value";

        harness.View.Submit();
        await WaitUntilAsync(() => started);

        await server.Served;
        Assert.Equal(
        [
            """{"type":"create_session","username":"alice"}""",
            """{"type":"post_auth_message_response","response":"secret-value"}""",
            """{"type":"start_session","cmd":["sway","--debug"],"env":["XDG_CURRENT_DESKTOP=sway","XDG_SESSION_DESKTOP=sway","XDG_SESSION_TYPE=wayland"]}""",
        ], server.Received);
        Assert.Equal(string.Empty, harness.View.Password);
    }

    [Fact]
    public async Task A_wrong_password_over_a_socket_shows_the_banner_and_cancels_the_session()
    {
        await using var server = FakeGreetdServer.Start([SecretPrompt, Rejected, Accepted]);
        var harness = Build(server.SocketPath);
        var started = false;
        harness.Presenter.SessionStarted += () => started = true;
        await harness.Presenter.InitializeAsync();
        harness.View.Password = "wrong";

        harness.View.Submit();
        await WaitUntilAsync(() => harness.View.Last.Banner is not null);

        await server.Served;
        Assert.False(started);
        Assert.Equal("Authentication failed. Try again.", harness.View.Last.Banner);
        Assert.Equal(3, server.Received.Count);
        Assert.Equal("""{"type":"cancel_session"}""", server.Received[2]);
        Assert.All(server.Received, line => Assert.DoesNotContain("start_session", line, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_refused_session_start_cancels_the_session_it_created()
    {
        await using var server = FakeGreetdServer.Start([SecretPrompt, Accepted, Rejected, Accepted]);
        var harness = Build(server.SocketPath);
        var started = false;
        harness.Presenter.SessionStarted += () => started = true;
        await harness.Presenter.InitializeAsync();
        harness.View.Password = "secret-value";

        harness.View.Submit();
        await WaitUntilAsync(() => harness.View.Last.Banner is not null);

        await server.Served;
        Assert.False(started);
        Assert.Equal(4, server.Received.Count);
        Assert.Contains("start_session", server.Received[2], StringComparison.Ordinal);
        Assert.Equal("""{"type":"cancel_session"}""", server.Received[3]);
    }

    [Fact]
    public async Task A_pam_that_keeps_asking_ends_the_attempt_with_a_cancel()
    {
        var replies = Enumerable.Repeat(SecretPrompt, 12).Append(Accepted).ToArray();
        await using var server = FakeGreetdServer.Start(replies);
        var harness = Build(server.SocketPath);
        await harness.Presenter.InitializeAsync();
        harness.View.Password = "secret-value";

        harness.View.Submit();
        await WaitUntilAsync(() => harness.View.Last.Banner is not null);

        await server.Served;
        Assert.Equal("greetd asked more questions than a login should.", harness.View.Last.Banner);
        Assert.Contains(server.Received, line => line.Contains("cancel_session", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_greetd_error_is_named_in_the_banner_and_the_session_cancelled()
    {
        const string Refused = """{"type":"error","error_type":"error","description":"the session worker failed"}""";
        await using var server = FakeGreetdServer.Start([SecretPrompt, Refused, Accepted]);
        var harness = Build(server.SocketPath);
        await harness.Presenter.InitializeAsync();
        harness.View.Password = "secret-value";

        harness.View.Submit();
        await WaitUntilAsync(() => harness.View.Last.Banner is not null);

        await server.Served;
        Assert.Equal("the session worker failed", harness.View.Last.Banner);
        Assert.Equal(3, server.Received.Count);
        Assert.Equal("""{"type":"cancel_session"}""", server.Received[2]);
    }

    [Fact]
    public async Task A_silent_greetd_times_out_and_the_attempt_is_cancelled()
    {
        await using var server = FakeGreetdServer.StartSilent();
        var harness = Build(server.SocketPath, TimeSpan.FromMilliseconds(100));
        await harness.Presenter.InitializeAsync();
        harness.View.Password = "secret-value";

        harness.View.Submit();
        await WaitUntilAsync(() => harness.View.Last.Banner is not null);

        Assert.Equal("greetd did not answer in time.", harness.View.Last.Banner);
        await WaitUntilAsync(() => server.Received.Any(line => line.Contains("cancel_session", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_failed_attempt_leaves_no_session_behind_for_the_next_one()
    {
        await using var server = FakeGreetdSessions.Start([SecretPrompt, Rejected], [SecretPrompt, Accepted]);
        var harness = Build(server.SocketPath);
        var started = false;
        harness.Presenter.SessionStarted += () => started = true;
        await harness.Presenter.InitializeAsync();

        harness.View.Password = "wrong";
        harness.View.Submit();
        await WaitUntilAsync(() => harness.View.Last.Banner is not null);

        harness.View.Password = "secret-value";
        harness.View.Submit();
        await WaitUntilAsync(() => started);

        await server.Served;
        Assert.True(started);
        Assert.Equal("""{"type":"cancel_session"}""", server.Received[2]);
        Assert.Contains(server.Received, line => line.Contains("start_session", StringComparison.Ordinal));
    }

    private static Harness Build(string socketPath, TimeSpan? exchangeTimeout = null)
    {
        var view = new FakeGreeterView();
        var options = new GreeterPresenterOptions
        {
            Connect = cancellationToken => GreetdClient.ConnectAsync(socketPath, cancellationToken),
            Users = new FakeUserDirectory([new GreeterUser("alice", 1000, "Alice")]),
            Sessions = new FakeSessionDirectory([new GreeterSession("Sway", ["sway", "--debug"], GreeterSessionKind.Wayland, "sway.desktop", "sway")]),
            Status = new SystemStatusReader(new FakeProcStatusSource(SystemStatus.Empty), new FakeBatteryReader(null)),
            LastSessions = new FakeLastSessions(),
            Power = new FakePowerService(),
            Branding = new BrandingLoader("/srv/absent/branding.json"),
            Time = new FixedTimeProvider(new DateTimeOffset(2026, 12, 12, 9, 5, 0, TimeSpan.Zero)),
            ExchangeTimeout = exchangeTimeout ?? TimeSpan.FromSeconds(60),
        };

        return new Harness(new GreeterPresenter(view, options), view);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("the greeter did not reach the expected state");
            }

            await Task.Delay(10);
        }
    }

    private sealed record Harness(GreeterPresenter Presenter, FakeGreeterView View);
}
