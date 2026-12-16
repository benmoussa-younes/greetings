// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.App.Tests.Fakes;
using Greetings.Core.Greetd;

namespace Greetings.App.Tests;

public sealed class AuthDiagnosticTests
{
    private const string SecretPrompt =
        """{"type":"auth_message","auth_message_type":"secret","auth_message":"Password: "}""";

    [Fact]
    public async Task The_diagnostic_answers_a_secret_prompt_and_reports_the_verdict()
    {
        var channel = new ScriptedChannel(SecretPrompt, """{"type":"success"}""");
        await using var client = GreetdClient.OverChannel(channel);
        var output = new StringWriter();

        var accepted = await AuthDiagnostic.ExchangeAsync(client, "alice", _ => "secret-value", output);

        Assert.True(accepted);
        Assert.Contains("prompt: Secret", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("answer: hidden", output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("12 characters", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("greetd: success", output.ToString(), StringComparison.Ordinal);
        Assert.Equal("secret-value", channel.Written[1].Split("\"response\":\"")[1].TrimEnd('}', '"'));
    }

    [Fact]
    public async Task The_diagnostic_reports_a_refused_password_without_printing_it()
    {
        var channel = new ScriptedChannel(
            SecretPrompt,
            """{"type":"error","error_type":"auth_error","description":"Authentication failed"}""");
        await using var client = GreetdClient.OverChannel(channel);
        var output = new StringWriter();

        var accepted = await AuthDiagnostic.ExchangeAsync(client, "alice", _ => "secret-value", output);

        Assert.False(accepted);
        Assert.Contains("greetd: error auth_error", output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("secret-value", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_diagnostic_answers_an_informative_prompt_with_an_empty_response()
    {
        var channel = new ScriptedChannel(
            """{"type":"auth_message","auth_message_type":"info","auth_message":"Waiting for the token"}""",
            """{"type":"success"}""");
        await using var client = GreetdClient.OverChannel(channel);
        var output = new StringWriter();

        var accepted = await AuthDiagnostic.ExchangeAsync(client, "alice", _ => "unused", output);

        Assert.True(accepted);
        Assert.Contains("answer: empty", output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("unused", output.ToString(), StringComparison.Ordinal);
    }
}
