// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Platform.Linux;
using Greetings.Core.Adapters;

namespace Greetings.Core.Tests.Adapters;

public sealed class LastSessionStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "greetings-state-" + Guid.NewGuid().ToString("N"));

    public LastSessionStoreTests()
    {
        Directory.CreateDirectory(_directory);
        File.SetUnixFileMode(_directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void A_written_session_is_read_back_for_the_same_account()
    {
        var store = new LastSessionStore(_directory, new LinuxAtomicFileWriterFactory());

        var written = store.Write("alice", "Sway");
        var read = store.Read("alice");

        Assert.True(written.IsSuccess);
        Assert.Equal("Sway", read.Value);
    }

    [Fact]
    public void An_account_without_a_record_reads_as_empty()
    {
        var store = new LastSessionStore(_directory, new LinuxAtomicFileWriterFactory());

        var read = store.Read("nobody-here");

        Assert.True(read.IsSuccess);
        Assert.Equal(string.Empty, read.Value);
    }

    [Fact]
    public void The_record_is_owner_only()
    {
        var store = new LastSessionStore(_directory, new LinuxAtomicFileWriterFactory());
        store.Write("alice", "Sway");

        var mode = File.GetUnixFileMode(Path.Combine(_directory, "alice"));

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, mode);
    }

    [Theory]
    [InlineData("../etc/shadow")]
    [InlineData("a/b")]
    [InlineData("..")]
    [InlineData("")]
    [InlineData("with space")]
    public void An_account_name_that_could_escape_the_directory_is_refused(string userName)
    {
        var store = new LastSessionStore(_directory, new LinuxAtomicFileWriterFactory());

        var read = store.Read(userName);
        var written = store.Write(userName, "Sway");

        Assert.True(read.TryGetError(out var readError));
        Assert.Equal(StateErrorCodes.InvalidUser, readError.Code);
        Assert.True(written.TryGetError(out var writeError));
        Assert.Equal(StateErrorCodes.InvalidUser, writeError.Code);
    }

    [Fact]
    public void A_dotted_account_name_that_stays_inside_is_accepted()
    {
        var store = new LastSessionStore(_directory, new LinuxAtomicFileWriterFactory());

        var written = store.Write("john.doe", "Sway");

        Assert.True(written.IsSuccess);
        Assert.Equal("Sway", store.Read("john.doe").Value);
    }

    [Fact]
    public void A_symbolic_link_is_never_followed_for_a_record()
    {
        var target = Path.Combine(_directory, "elsewhere");
        File.WriteAllText(target, "Sway\n");
        File.CreateSymbolicLink(Path.Combine(_directory, "alice"), target);
        var store = new LastSessionStore(_directory, new LinuxAtomicFileWriterFactory());

        var read = store.Read("alice");

        Assert.True(read.TryGetError(out var error));
        Assert.Equal(StateErrorCodes.ReadFailed, error.Code);
    }

    [Theory]
    [InlineData("line\nbreak")]
    [InlineData("")]
    public void A_session_name_that_is_not_one_line_is_refused(string sessionName)
    {
        var store = new LastSessionStore(_directory, new LinuxAtomicFileWriterFactory());

        var written = store.Write("alice", sessionName);

        Assert.True(written.TryGetError(out var error));
        Assert.Equal(StateErrorCodes.InvalidSession, error.Code);
    }

    [Fact]
    public void An_oversized_session_name_is_refused()
    {
        var store = new LastSessionStore(_directory, new LinuxAtomicFileWriterFactory());

        var written = store.Write("alice", new string('x', 129));

        Assert.True(written.TryGetError(out var error));
        Assert.Equal(StateErrorCodes.InvalidSession, error.Code);
    }

    [Fact]
    public void A_group_writable_directory_is_refused()
    {
        var directory = Path.Combine(_directory, "shared");
        Directory.CreateDirectory(directory);
        File.SetUnixFileMode(
            directory,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
            UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute);
        var store = new LastSessionStore(directory, new LinuxAtomicFileWriterFactory());

        var written = store.Write("alice", "Sway");

        Assert.True(written.TryGetError(out var error));
        Assert.Equal(StateErrorCodes.WriteFailed, error.Code);
    }

    [Fact]
    public void The_store_creates_its_directory_owner_only()
    {
        var directory = Path.Combine(_directory, "fresh");
        var store = new LastSessionStore(directory, new LinuxAtomicFileWriterFactory());

        Assert.True(store.Write("alice", "Sway").IsSuccess);

        Assert.Equal(
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
            File.GetUnixFileMode(directory));
    }

    [Fact]
    public void A_second_write_replaces_the_first()
    {
        var store = new LastSessionStore(_directory, new LinuxAtomicFileWriterFactory());

        store.Write("alice", "Sway");
        store.Write("alice", "GNOME");

        Assert.Equal("GNOME", store.Read("alice").Value);
    }
}
