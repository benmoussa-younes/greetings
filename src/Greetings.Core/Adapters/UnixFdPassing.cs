// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Greetings.Core.Adapters;

[SupportedOSPlatform("linux")]
public static class UnixFdPassing
{
    private const int SolSocket = 1;

    private const int ScmRights = 1;

    private const int ControlHeaderSize = 16;

    private const int MaximumControlBytes = 256;

    public static void Send(Socket socket, ReadOnlySpan<byte> payload, IReadOnlyList<int> descriptors)
    {
        ArgumentNullException.ThrowIfNull(socket);
        ArgumentNullException.ThrowIfNull(descriptors);

        var payloadPointer = Marshal.AllocHGlobal(Math.Max(payload.Length, 1));
        var vectorPointer = Marshal.AllocHGlobal(Marshal.SizeOf<IoVector>());
        var controlPointer = Marshal.AllocHGlobal(MaximumControlBytes);
        try
        {
            var data = payload.ToArray();
            Marshal.Copy(data, 0, payloadPointer, data.Length);
            Marshal.StructureToPtr(new IoVector { Base = payloadPointer, Length = (nuint)data.Length }, vectorPointer, false);

            var controlLength = descriptors.Count == 0 ? 0 : ControlHeaderSize + (sizeof(int) * descriptors.Count);
            for (var index = 0; index < MaximumControlBytes; index++)
            {
                Marshal.WriteByte(controlPointer, index, 0);
            }

            if (controlLength > 0)
            {
                Marshal.WriteInt64(controlPointer, 0, controlLength);
                Marshal.WriteInt32(controlPointer, 8, SolSocket);
                Marshal.WriteInt32(controlPointer, 12, ScmRights);
                for (var index = 0; index < descriptors.Count; index++)
                {
                    Marshal.WriteInt32(controlPointer, ControlHeaderSize + (index * sizeof(int)), descriptors[index]);
                }
            }

            var header = new MessageHeader
            {
                Vector = vectorPointer,
                VectorLength = 1,
                Control = controlPointer,
                ControlLength = (nuint)controlLength,
            };

            if (SendMessage(Descriptor(socket), ref header, 0) < 0)
            {
                throw new IOException($"sendmsg failed ({Marshal.GetLastPInvokeError()}).");
            }
        }
        finally
        {
            Marshal.FreeHGlobal(payloadPointer);
            Marshal.FreeHGlobal(vectorPointer);
            Marshal.FreeHGlobal(controlPointer);
        }
    }

    public static (int[] Descriptors, byte[] Payload) Receive(Socket socket, int maximumPayload)
    {
        ArgumentNullException.ThrowIfNull(socket);
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumPayload, 1);

        var payloadPointer = Marshal.AllocHGlobal(maximumPayload);
        var vectorPointer = Marshal.AllocHGlobal(Marshal.SizeOf<IoVector>());
        var controlPointer = Marshal.AllocHGlobal(MaximumControlBytes);
        try
        {
            Marshal.StructureToPtr(new IoVector { Base = payloadPointer, Length = (nuint)maximumPayload }, vectorPointer, false);
            for (var index = 0; index < MaximumControlBytes; index++)
            {
                Marshal.WriteByte(controlPointer, index, 0);
            }

            var header = new MessageHeader
            {
                Vector = vectorPointer,
                VectorLength = 1,
                Control = controlPointer,
                ControlLength = MaximumControlBytes,
            };

            var read = ReceiveMessage(Descriptor(socket), ref header, 0);
            if (read < 0)
            {
                throw new IOException($"recvmsg failed ({Marshal.GetLastPInvokeError()}).");
            }

            var payload = new byte[read];
            Marshal.Copy(payloadPointer, payload, 0, read);

            var descriptors = new List<int>();
            var controlLength = (long)Marshal.ReadInt64(controlPointer);
            if (controlLength > ControlHeaderSize && Marshal.ReadInt32(controlPointer, 8) == SolSocket && Marshal.ReadInt32(controlPointer, 12) == ScmRights)
            {
                for (var offset = ControlHeaderSize; offset + sizeof(int) <= controlLength; offset += sizeof(int))
                {
                    descriptors.Add(Marshal.ReadInt32(controlPointer, offset));
                }
            }

            return ([.. descriptors], payload);
        }
        finally
        {
            Marshal.FreeHGlobal(payloadPointer);
            Marshal.FreeHGlobal(vectorPointer);
            Marshal.FreeHGlobal(controlPointer);
        }
    }

    private static int Descriptor(Socket socket) => checked((int)socket.Handle);

    [StructLayout(LayoutKind.Sequential)]
    private struct IoVector
    {
        public IntPtr Base;

        public nuint Length;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MessageHeader
    {
        public IntPtr Name;

        public uint NameLength;

        public IntPtr Vector;

        public nuint VectorLength;

        public IntPtr Control;

        public nuint ControlLength;

        public int Flags;
    }

    [DllImport("libc", EntryPoint = "sendmsg", SetLastError = true)]
    private static extern int SendMessage(int descriptor, ref MessageHeader header, int flags);

    [DllImport("libc", EntryPoint = "recvmsg", SetLastError = true)]
    private static extern int ReceiveMessage(int descriptor, ref MessageHeader header, int flags);
}
