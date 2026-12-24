// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal static class SessionWorker
{
    private const int MaxArguments = 32;

    private const int MaxEnvironment = 64;

    private const int MaxItemBytes = 4096;

    private const int MaxLineCharacters = 65536;

    private const string InvalidSelection = "the session choice could not be read";

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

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
                if (!TryDecodeStart(line, out var terminal, out var selectedCommand, out var selectedEnvironment))
                {
                    writer.WriteLine($"fail {Encode(InvalidSelection)}");
                    continue;
                }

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
                var effectiveCommand = selectedCommand.Count == 0 ? new[] { command } : selectedCommand;
                var definition = SessionDefinition.For(
                    new SessionRequest(account.Value, terminal, selectedEnvironment, authenticated.Environment),
                    effectiveCommand);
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

    internal static bool IsValidSelection(IReadOnlyList<string> command, IReadOnlyList<string> environment)
    {
        if (command.Count > MaxArguments || environment.Count > MaxEnvironment)
        {
            return false;
        }

        if (command.Count > 0 && string.IsNullOrWhiteSpace(command[0]))
        {
            return false;
        }

        foreach (var argument in command)
        {
            if (!IsValidItem(argument, allowEmpty: true))
            {
                return false;
            }
        }

        foreach (var variable in environment)
        {
            if (!IsValidEnvironment(variable))
            {
                return false;
            }
        }

        return true;
    }

    internal static bool TryEncodeStart(
        string terminal,
        IReadOnlyList<string> command,
        IReadOnlyList<string> environment,
        out string line)
    {
        line = string.Empty;
        if (string.IsNullOrEmpty(terminal) ||
            !IsValidItem(terminal, allowEmpty: false) ||
            !IsValidSelection(command, environment))
        {
            return false;
        }

        var parts = new List<string>(4 + (command.Count * 2) + (environment.Count * 2))
        {
            "start",
            Encode(terminal),
            command.Count.ToString(CultureInfo.InvariantCulture),
        };
        foreach (var argument in command)
        {
            parts.Add(Encode(argument));
        }

        parts.Add(environment.Count.ToString(CultureInfo.InvariantCulture));
        foreach (var variable in environment)
        {
            parts.Add(Encode(variable));
        }

        var candidate = string.Join(' ', parts);
        if (candidate.Length > MaxLineCharacters)
        {
            return false;
        }

        line = candidate;
        return true;
    }

    internal static bool TryDecodeStart(
        string line,
        out string terminal,
        out IReadOnlyList<string> command,
        out IReadOnlyList<string> environment)
    {
        terminal = string.Empty;
        command = [];
        environment = [];
        if (line.Length > MaxLineCharacters || !line.StartsWith("start ", StringComparison.Ordinal))
        {
            return false;
        }

        var tokens = line.Split(' ');
        if (tokens.Length < 4)
        {
            return false;
        }

        var index = 1;
        if (!TryDecodeToken(tokens[index++], out terminal) ||
            string.IsNullOrEmpty(terminal) ||
            !IsValidItem(terminal, allowEmpty: false) ||
            !TryReadCount(tokens[index++], MaxArguments, out var commandCount) ||
            index + commandCount >= tokens.Length)
        {
            return false;
        }

        var arguments = new List<string>(commandCount);
        for (var position = 0; position < commandCount; position++)
        {
            if (!TryDecodeToken(tokens[index++], out var argument) || !IsValidItem(argument, allowEmpty: true))
            {
                return false;
            }

            arguments.Add(argument);
        }

        if (!TryReadCount(tokens[index++], MaxEnvironment, out var environmentCount) ||
            tokens.Length - index != environmentCount)
        {
            return false;
        }

        var variables = new List<string>(environmentCount);
        for (var position = 0; position < environmentCount; position++)
        {
            if (!TryDecodeToken(tokens[index++], out var variable) || !IsValidEnvironment(variable))
            {
                return false;
            }

            variables.Add(variable);
        }

        if (!IsValidSelection(arguments, variables))
        {
            return false;
        }

        command = arguments;
        environment = variables;
        return true;
    }

    private static bool TryReadCount(string token, int maximum, out int count) =>
        int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out count) &&
        count >= 0 &&
        count <= maximum;

    private static bool TryDecodeToken(string token, out string value)
    {
        value = string.Empty;
        if (token.Length == 0 || token.Length > MaxItemBytes * 2)
        {
            return false;
        }

        try
        {
            value = StrictUtf8.GetString(Convert.FromBase64String(token));
            return true;
        }
        catch (Exception exception) when (exception is FormatException or DecoderFallbackException)
        {
            return false;
        }
    }

    private static bool IsValidEnvironment(string variable)
    {
        var separator = variable.IndexOf('=', StringComparison.Ordinal);
        return separator > 0 && IsValidItem(variable, allowEmpty: false);
    }

    private static bool IsValidItem(string value, bool allowEmpty)
    {
        if ((!allowEmpty && value.Length == 0) || value.Length > MaxItemBytes)
        {
            return false;
        }

        foreach (var character in value)
        {
            if (character is '\0' or '\r' or '\n')
            {
                return false;
            }
        }

        return StrictUtf8.GetByteCount(value) <= MaxItemBytes;
    }

    private static string Encode(string value) => Convert.ToBase64String(Encoding.UTF8.GetBytes(value));

    private static string Decode(string value) => Encoding.UTF8.GetString(Convert.FromBase64String(value));

    private static void CloseDescriptorAcrossExec() => _ = SetFlag(3, 2, 1);

    [DllImport("libc", EntryPoint = "fcntl", SetLastError = true)]
    private static extern int SetFlag(int descriptor, int command, int argument);
}
