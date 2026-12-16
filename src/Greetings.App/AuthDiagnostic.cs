// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.Core.Greetd;

namespace Greetings.App;

internal static class AuthDiagnostic
{
    internal const string Flag = "--diagnose-auth";

    internal const string SocketFlag = "--socket";

    private const int MaximumAnswers = 8;

    internal static int Run(IReadOnlyList<string> arguments, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(output);

        var user = ValueAfter(arguments, Flag);
        if (string.IsNullOrWhiteSpace(user))
        {
            output.WriteLine($"usage: greetings {Flag} <account> [{SocketFlag} <path>]");
            return 2;
        }

        var socket = ValueAfter(arguments, SocketFlag)
            ?? GreetdEndpoints.ResolveSocketPath(Environment.GetEnvironmentVariable);
        output.WriteLine($"socket: {socket}");

        var connected = GreetdClient.ConnectAsync(socket).AsTask().GetAwaiter().GetResult();
        if (connected.TryGetError(out var connectError))
        {
            output.WriteLine($"connect: {connectError.Code}: {connectError.Message}");
            return 1;
        }

        var client = connected.Value;
        try
        {
            var result = ExchangeAsync(client, user, ReadSecret, output).GetAwaiter().GetResult();
            return result ? 0 : 1;
        }
        finally
        {
            client.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    internal static async Task<bool> ExchangeAsync(
        GreetdClient client,
        string user,
        Func<TextWriter, string> readPassword,
        TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(output);

        var reply = await client.CreateSessionAsync(user).ConfigureAwait(false);
        for (var answers = 0; answers <= MaximumAnswers; answers++)
        {
            if (reply.TryGetError(out var error))
            {
                output.WriteLine($"codec: {error.Code}: {error.Message}");
                return false;
            }

            var value = reply.Value;
            if (value.Kind == GreetdReplyKind.Success)
            {
                output.WriteLine("greetd: success");
                return true;
            }

            if (value.Kind == GreetdReplyKind.Failure)
            {
                output.WriteLine($"greetd: error {value.ErrorType}: {value.Message}");
                return false;
            }

            output.WriteLine($"prompt: {value.AuthKind} \"{value.Message}\"");

            string answer;
            if (value.AuthKind is GreetdAuthKind.Secret or GreetdAuthKind.Visible)
            {
                answer = readPassword(output);
                output.WriteLine("answer: hidden");
            }
            else
            {
                answer = string.Empty;
                output.WriteLine("answer: empty (informative)");
            }

            reply = await client.RespondAsync(answer).ConfigureAwait(false);
        }

        output.WriteLine("greetd: too many prompts");
        return false;
    }

    private static string? ValueAfter(IReadOnlyList<string> arguments, string flag)
    {
        for (var index = 0; index < arguments.Count - 1; index++)
        {
            if (arguments[index] == flag)
            {
                return arguments[index + 1];
            }
        }

        return null;
    }

    private static string ReadSecret(TextWriter output)
    {
        output.Write("password: ");
        output.Flush();

        var characters = new List<char>();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                break;
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                if (characters.Count > 0)
                {
                    characters.RemoveAt(characters.Count - 1);
                }

                continue;
            }

            if (!char.IsControl(key.KeyChar))
            {
                characters.Add(key.KeyChar);
            }
        }

        output.WriteLine();
        return new string([.. characters]);
    }
}
