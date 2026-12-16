// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Platform.Linux;
using Core.Results;
using Greetings.Core.Models;

namespace Greetings.Core.Adapters;

public sealed class PasswdUserDirectory : IUserDirectory
{
    public const string DefaultPath = "/etc/passwd";

    private readonly string _path;
    private readonly TextFileStore _store;

    public PasswdUserDirectory(string path = DefaultPath, long maximumBytes = 1_048_576)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        _path = path;
        _store = new TextFileStore(maximumBytes);
    }

    public Result<IReadOnlyList<GreeterUser>> Read()
    {
        var read = _store.ReadNoFollow(_path);
        if (read.TryGetError(out var error))
        {
            return Result<IReadOnlyList<GreeterUser>>.Failure(new CoreError(
                UserErrorCodes.Unreadable,
                $"The account list could not be read ({error.Code})."));
        }

        return Result<IReadOnlyList<GreeterUser>>.Success(PasswdParser.Read(read.Value.Text));
    }
}
