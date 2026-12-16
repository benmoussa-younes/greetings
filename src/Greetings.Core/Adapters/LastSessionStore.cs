// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text;
using Core.Platform;
using Core.Platform.Linux;
using Core.Results;

namespace Greetings.Core.Adapters;

public sealed class LastSessionStore : ILastSessionStore
{
    public const string DefaultDirectory = "/var/lib/greetings/last-session";

    private const int MaximumSessionNameLength = 128;

    private readonly string _directory;
    private readonly IAtomicFileWriterFactory _files;
    private readonly TextFileStore _store = new(4096);

    public LastSessionStore(string? directory = null, IAtomicFileWriterFactory? files = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory ?? DefaultDirectory);

        _directory = string.IsNullOrWhiteSpace(directory) ? DefaultDirectory : directory;
        _files = files ?? new LinuxAtomicFileWriterFactory();
    }

    public Result<string> Read(string userName)
    {
        if (!AccountName.IsSafe(userName))
        {
            return InvalidUser(userName);
        }

        var path = PathFor(userName);
        var read = _store.ReadNoFollow(path);
        if (read.TryGetError(out _))
        {
            return File.Exists(path)
                ? Result<string>.Failure(new CoreError(
                    StateErrorCodes.ReadFailed,
                    $"The last session of {userName} could not be read."))
                : Result<string>.Success(string.Empty);
        }

        return Result<string>.Success(read.Value.Text.Trim());
    }

    public Result<string> Write(string userName, string sessionName)
    {
        ArgumentNullException.ThrowIfNull(sessionName);

        if (!AccountName.IsSafe(userName))
        {
            return InvalidUser(userName);
        }

        if (!IsSafeSessionName(sessionName))
        {
            return Result<string>.Failure(new CoreError(
                StateErrorCodes.InvalidSession,
                "A session name must be one non-empty line of at most 128 characters."));
        }

        try
        {
            _files.EnsureDirectory(_directory, ownerOnly: true);
            return Append(userName, sessionName);
        }
        catch (Exception exception) when (IsBoundaryFailure(exception))
        {
            return Result<string>.Failure(new CoreError(
                StateErrorCodes.WriteFailed,
                $"The last session of {userName} could not be written ({exception.GetType().Name})."));
        }
    }

    internal static bool IsSafeSessionName(string sessionName)
    {
        if (string.IsNullOrWhiteSpace(sessionName) || sessionName.Length > MaximumSessionNameLength)
        {
            return false;
        }

        foreach (var character in sessionName)
        {
            if (char.IsControl(character))
            {
                return false;
            }
        }

        return true;
    }

    private Result<string> Append(string userName, string sessionName)
    {
        var path = PathFor(userName);
        var created = _files.Create(path, new AtomicFileOptions());
        if (created.TryGetError(out var createError))
        {
            return Result<string>.Failure(new CoreError(
                StateErrorCodes.WriteFailed,
                $"The last session of {userName} could not be written ({createError.Code})."));
        }

        using var writer = created.Value;
        var payload = Encoding.UTF8.GetBytes(sessionName + "\n");
        writer.Stream.Write(payload, 0, payload.Length);
        var committed = writer.Commit();
        if (committed.TryGetError(out var commitError) || !committed.Value)
        {
            return Result<string>.Failure(new CoreError(
                StateErrorCodes.WriteFailed,
                $"The last session of {userName} could not be committed ({commitError?.Code ?? "unknown"})."));
        }

        return Result<string>.Success(path);
    }

    private string PathFor(string userName) => Path.Combine(_directory, userName);

    private static Result<string> InvalidUser(string userName) =>
        Result<string>.Failure(new CoreError(
            StateErrorCodes.InvalidUser,
            $"`{userName}` is not an account name this store accepts."));

    private static bool IsBoundaryFailure(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException;
}
