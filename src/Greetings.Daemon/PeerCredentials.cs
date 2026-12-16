// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Core.Results;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal static class PeerCredentials
{
    private const int SocketLevel = 1;

    private const int PeerCredentialsOption = 17;

    internal readonly record struct Peer(int Pid, uint Uid, uint Gid);

    internal static Result<Peer> Read(Socket peer)
    {
        ArgumentNullException.ThrowIfNull(peer);

        var value = default(Ucred);
        var length = Marshal.SizeOf<Ucred>();
        var result = GetSocketOption(checked((int)peer.Handle), SocketLevel, PeerCredentialsOption, out value, ref length);
        return result == 0
            ? Result<Peer>.Success(new Peer(value.Pid, value.Uid, value.Gid))
            : Result<Peer>.Failure(new CoreError("peer.credentials", $"peer credentials could not be read ({Marshal.GetLastPInvokeError()})."));
    }

    internal static uint CurrentUid() => GetEffectiveUserId();

    [StructLayout(LayoutKind.Sequential)]
    private struct Ucred
    {
        public int Pid;

        public uint Uid;

        public uint Gid;
    }

    [DllImport("libc", EntryPoint = "getsockopt", SetLastError = true)]
    private static extern int GetSocketOption(int descriptor, int level, int option, out Ucred value, ref int length);

    [DllImport("libc", EntryPoint = "geteuid")]
    private static extern uint GetEffectiveUserId();
}

internal sealed class PeerPolicy(uint uid, Func<int, bool>? mayConnect = null, bool allowRoot = false)
{
    private readonly uint _uid = uid;

    private readonly Func<int, bool>? _mayConnect = mayConnect;

    private readonly bool _allowRoot = allowRoot;

    internal static PeerPolicy ForCurrentUser() => new(PeerCredentials.CurrentUid());

    internal bool Allows(PeerCredentials.Peer peer) =>
        (peer.Uid == _uid || (_allowRoot && peer.Uid == 0)) &&
        (_mayConnect?.Invoke(peer.Pid) ?? true);
}
