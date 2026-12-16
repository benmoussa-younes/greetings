// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Greetings.Daemon.Tests;

[SupportedOSPlatform("linux")]
public sealed class LogindSessionStateTests
{
    [Fact]
    public void An_active_user_session_on_the_terminal_is_adopted()
    {
        using var directory = new TemporaryDirectory();
        directory.File("7", """
# This is private data. Do not parse.
ACTIVE=1
STATE=active
CLASS=user
VTNR=1
USER=tester
""");
        directory.File("8", "ACTIVE=1\nSTATE=active\nCLASS=manager\nVTNR=1\nUSER=tester\n");
        directory.File("11", "ACTIVE=1\nSTATE=active\nCLASS=user\nVTNR=-1\nUSER=other\n");

        Assert.Equal(("7", "tester"), LogindSessionState.TryFindSession(directory.Path, 1));
    }

    [Fact]
    public void An_inactive_session_on_another_terminal_is_not_adopted()
    {
        using var directory = new TemporaryDirectory();
        directory.File("3", "ACTIVE=0\nSTATE=online\nCLASS=user\nVTNR=1\nUSER=tester\n");
        directory.File("4", "ACTIVE=1\nSTATE=active\nCLASS=user\nVTNR=2\nUSER=tester\n");

        Assert.Null(LogindSessionState.TryFindSession(directory.Path, 1));
    }

    [Fact]
    public void A_missing_directory_is_not_an_error()
    {
        Assert.Null(LogindSessionState.TryFindSession(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()), 1));
    }

    [Fact]
    public void A_session_reference_fifo_is_not_read()
    {
        using var directory = new TemporaryDirectory();
        Assert.Equal(0, MakeFifo(Path.Combine(directory.Path, "1.ref"), 384));
        directory.File("7", """
# This is private data. Do not parse.
ACTIVE=1
STATE=active
CLASS=user
VTNR=1
USER=tester
""");

        Assert.Equal(("7", "tester"), LogindSessionState.TryFindSession(directory.Path, 1));
    }

    [DllImport("libc", EntryPoint = "mkfifo", SetLastError = true)]
    private static extern int MakeFifo(string path, uint mode);

    private sealed class TemporaryDirectory : IDisposable
    {
        internal TemporaryDirectory()
        {
            Path = Directory.CreateTempSubdirectory("greetingsd-sessions-").FullName;
        }

        internal string Path { get; }

        internal void File(string name, string content) => System.IO.File.WriteAllText(System.IO.Path.Combine(Path, name), content);

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}
