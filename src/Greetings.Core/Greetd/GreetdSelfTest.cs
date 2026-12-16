// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers.Binary;
using System.Text;
using Core.Results;

namespace Greetings.Core.Greetd;

public static class GreetdSelfTest
{
    private const string UserName = "self-test";
    private const string Password = "not-a-real-password";

    public static int Run(TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(output);

        var channel = new ScriptedChannel(
        [
            """{"type":"auth_message","auth_message_type":"secret","auth_message":"Password: "}""",
            """{"type":"success"}""",
            """{"type":"success"}""",
        ]);

        var result = DriveAsync(channel).GetAwaiter().GetResult();
        if (result.TryGetError(out var error))
        {
            output.WriteLine($"SELF-TEST FAIL: {error.Code}: {error.Message}");
            return 1;
        }

        if (channel.Written.Count != 3)
        {
            output.WriteLine($"SELF-TEST FAIL: greetd received {channel.Written.Count} requests, expected 3");
            return 1;
        }

        if (channel.Written[0] != """{"type":"create_session","username":"self-test"}""")
        {
            output.WriteLine($"SELF-TEST FAIL: create_session encoded as {channel.Written[0]}");
            return 1;
        }

        if (!channel.PrefixesMatchPayloads)
        {
            output.WriteLine("SELF-TEST FAIL: a request frame carried a wrong length prefix");
            return 1;
        }

        return 0;
    }

    private static async Task<Result<bool>> DriveAsync(ScriptedChannel channel)
    {
        await using var client = GreetdClient.OverChannel(channel);

        var created = await client.CreateSessionAsync(UserName).ConfigureAwait(false);
        if (created.TryGetError(out var createError))
        {
            return Result<bool>.Failure(createError);
        }

        if (!created.Value.ExpectsSecret)
        {
            return Fail("create_session did not ask for a secret");
        }

        var answered = await client.RespondAsync(Password).ConfigureAwait(false);
        if (answered.TryGetError(out var answerError))
        {
            return Result<bool>.Failure(answerError);
        }

        if (!answered.Value.IsSuccess)
        {
            return Fail("the authentication response was not accepted");
        }

        var started = await client.StartSessionAsync(
            [GreetdEndpoints.SessionCommand, "-s", "--", "greetings"],
            []).ConfigureAwait(false);
        if (started.TryGetError(out var startError))
        {
            return Result<bool>.Failure(startError);
        }

        return started.Value.IsSuccess
            ? Result<bool>.Success(true)
            : Fail("start_session was not accepted");
    }

    private static Result<bool> Fail(string reason) =>
        Result<bool>.Failure(new CoreError(GreetdErrorCodes.UnexpectedMessage, reason));

    private sealed class ScriptedChannel(IReadOnlyList<string> replies) : IGreetdChannel
    {
        private int _next;

        public List<string> Written { get; } = [];

        public bool PrefixesMatchPayloads { get; private set; } = true;

        public ValueTask<Result<int>> WriteAsync(ReadOnlyMemory<byte> frame, CancellationToken cancellationToken)
        {
            var announced = BinaryPrimitives.ReadInt32LittleEndian(frame.Span);
            var payload = frame.Span[GreetdProtocol.LengthPrefixBytes..];
            if (announced != payload.Length)
            {
                PrefixesMatchPayloads = false;
            }

            Written.Add(Encoding.UTF8.GetString(payload));
            return ValueTask.FromResult(Result<int>.Success(frame.Length));
        }

        public ValueTask<Result<byte[]>> ReadFrameAsync(CancellationToken cancellationToken)
        {
            if (_next == replies.Count)
            {
                return ValueTask.FromResult(Result<byte[]>.Failure(new CoreError(
                    GreetdErrorCodes.ReadFailed,
                    "the scripted greetd ran out of answers")));
            }

            var payload = Encoding.UTF8.GetBytes(replies[_next]);
            var frame = new byte[GreetdProtocol.LengthPrefixBytes + payload.Length];
            BinaryPrimitives.WriteInt32LittleEndian(frame, payload.Length);
            payload.CopyTo(frame, GreetdProtocol.LengthPrefixBytes);
            _next += 1;
            return ValueTask.FromResult(Result<byte[]>.Success(frame));
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
