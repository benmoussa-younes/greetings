// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.Core.Adapters;

namespace Greetings.Core.Tests.Adapters;

public sealed class PasswdUserDirectoryTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "greetings-passwd-" + Guid.NewGuid().ToString("N"));

    public PasswdUserDirectoryTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void A_readable_passwd_file_yields_its_accounts()
    {
        var path = Path.Combine(_directory, "passwd");
        File.WriteAllText(path, "alice:x:1000:1000::/srv/accounts/alice:/bin/bash\n");
        var directory = new PasswdUserDirectory(path);

        var users = directory.Read();

        Assert.True(users.IsSuccess);
        Assert.Equal("alice", Assert.Single(users.Value).Name);
    }

    [Fact]
    public void A_missing_passwd_file_is_a_named_failure()
    {
        var directory = new PasswdUserDirectory(Path.Combine(_directory, "absent"));

        var users = directory.Read();

        Assert.True(users.TryGetError(out var error));
        Assert.Equal(UserErrorCodes.Unreadable, error.Code);
    }
}
