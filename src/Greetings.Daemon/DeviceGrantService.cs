// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Text;
using Greetings.Core.Adapters;
using Microsoft.Win32.SafeHandles;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal sealed class DeviceGrantService(string cardPath, IReadOnlyList<string> inputPaths, string vtPath)
{
    private readonly object _gate = new object();

    private SafeFileHandle? _card;

    internal IReadOnlyList<string> Inputs => inputPaths;

    internal Func<int, bool>? GrantGate { get; set; }

    internal SafeFileHandle? TakeCard()
    {
        lock (_gate)
        {
            var card = _card;
            _card = null;
            return card;
        }
    }

    internal void RetainCard(SafeFileHandle card)
    {
        ArgumentNullException.ThrowIfNull(card);

        lock (_gate)
        {
            _card?.Dispose();
            _card = card;
        }
    }

    internal bool TrySend(Socket peer, int peerPid = -1)
    {
        ArgumentNullException.ThrowIfNull(peer);

        lock (_gate)
        {
            if (GrantGate is { } gate && !gate(peerPid))
            {
                Console.Error.WriteLine("greetingsd: the device grant was refused for this peer.");
                return false;
            }

            SafeFileHandle? card = null;
            var keepCard = false;
            var handles = new List<SafeFileHandle>();
            try
            {
                if (_card is null)
                {
                    _card = File.OpenHandle(cardPath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
                }

                card = _card;
                handles.Add(card);
                if (!DrmControl.TrySetMaster((int)card.DangerousGetHandle()))
                {
                    Console.Error.WriteLine($"greetingsd: {cardPath} is held by another master; the greeter will not draw.");
                }

                var terminal = File.OpenHandle(vtPath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
                handles.Add(terminal);

                var grant = new DeviceGrant(0, 1, inputPaths);
                var descriptors = handles.Select(handle => (int)handle.DangerousGetHandle()).ToArray();
                UnixFdPassing.Send(peer, Encoding.UTF8.GetBytes(grant.Encode()), descriptors);
                keepCard = true;
                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SocketException)
            {
                Console.Error.WriteLine($"greetingsd: the devices were not granted ({exception.GetType().Name}).");
                return false;
            }
            finally
            {
                if (!keepCard && card is not null && ReferenceEquals(_card, card))
                {
                    _card = null;
                }

                foreach (var handle in handles)
                {
                    if (!keepCard || handle != card)
                    {
                        handle.Dispose();
                    }
                }
            }
        }
    }
}
