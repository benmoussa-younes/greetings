// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal static class SessionWorker
{
    internal static int Run(string descriptor, string user, string command)
    {
        if (!int.TryParse(descriptor, out var descriptorNumber) || descriptorNumber < 3 || user.Length == 0 || command.Length == 0)
        {
            Console.Error.WriteLine("greetingsd: a session worker needs a descriptor, an account and a session command.");
            return 2;
        }

        using var stream = new FileStream(
            new SafeFileHandle((nint)descriptorNumber, ownsHandle: false),
            FileAccess.ReadWrite,
            bufferSize: 4096);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        using var writer = new StreamWriter(stream, Encoding.UTF8) { AutoFlush = true };

        var pam = new LibPamAuthenticator();
        IPamSession? authenticated = null;
        string? openedTerminal = null;
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith("auth ", StringComparison.Ordinal))
            {
                var attempt = pam.Authenticate(user, Decode(line["auth ".Length..]));
                if (attempt.TryGetError(out var error))
                {
                    writer.WriteLine($"fail {Encode(error.Message)}");
                    continue;
                }

                authenticated?.Dispose();
                authenticated = attempt.Value;
                openedTerminal = null;
                writer.WriteLine("ok");
                continue;
            }

            if (line.StartsWith("open ", StringComparison.Ordinal))
            {
                var terminal = line["open ".Length..];
                if (authenticated is null)
                {
                    writer.WriteLine("fail nothing-was-authenticated");
                    continue;
                }

                if (openedTerminal is not null)
                {
                    writer.WriteLine(openedTerminal == terminal ? "ok" : "fail already-opened");
                    continue;
                }

                var prepared = authenticated.Open(terminal);
                if (prepared.TryGetError(out var prepareError))
                {
                    writer.WriteLine($"fail {Encode(prepareError.Message)}");
                    continue;
                }

                openedTerminal = terminal;
                writer.WriteLine("ok");
                continue;
            }

            if (line.StartsWith("start ", StringComparison.Ordinal))
            {
                var terminal = line["start ".Length..];
                if (authenticated is null)
                {
                    writer.WriteLine("fail nothing-was-authenticated");
                    continue;
                }

                if (openedTerminal is null)
                {
                    var opened = authenticated.Open(terminal);
                    if (opened.TryGetError(out var openError))
                    {
                        writer.WriteLine($"fail {Encode(openError.Message)}");
                        continue;
                    }

                    openedTerminal = terminal;
                }
                else if (openedTerminal != terminal)
                {
                    writer.WriteLine("fail already-opened");
                    continue;
                }

                var account = Account.Lookup(user);
                if (account.TryGetError(out var accountError))
                {
                    writer.WriteLine($"fail {Encode(accountError.Message)}");
                    continue;
                }

                CloseDescriptorAcrossExec();
                var definition = SessionDefinition.For(new SessionRequest(account.Value, terminal, [], authenticated.Environment), command);
                var launched = SessionExecutor.Start(account.Value, definition);
                if (launched.TryGetError(out var launchError))
                {
                    writer.WriteLine($"fail {Encode(launchError.Message)}");
                    continue;
                }

                writer.Dispose();
                reader.Dispose();
                stream.Dispose();
                var status = SessionExecutor.Wait(launched.Value);
                _ = authenticated.Close();
                authenticated.Dispose();
                authenticated = null;
                return SessionExecutor.ExitCode(status);
            }

            if (line == "cancel")
            {
                authenticated?.Dispose();
                authenticated = null;
                openedTerminal = null;
                writer.WriteLine("ok");
                return 0;
            }

            writer.WriteLine("fail unknown-request");
        }

        authenticated?.Dispose();
        return 0;
    }

    private static string Encode(string value) => Convert.ToBase64String(Encoding.UTF8.GetBytes(value));

    private static string Decode(string value) => Encoding.UTF8.GetString(Convert.FromBase64String(value));

    private static void CloseDescriptorAcrossExec() => _ = SetFlag(3, 2, 1);

    [DllImport("libc", EntryPoint = "fcntl", SetLastError = true)]
    private static extern int SetFlag(int descriptor, int command, int argument);
}
