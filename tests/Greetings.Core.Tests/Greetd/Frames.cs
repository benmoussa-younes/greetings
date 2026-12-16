// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers.Binary;
using System.Text;

using Greetings.Core.Greetd;

namespace Greetings.Core.Tests.Greetd;

internal static class Frames
{
    internal static byte[] Of(string json)
    {
        var payload = Encoding.UTF8.GetBytes(json);
        var frame = new byte[GreetdProtocol.LengthPrefixBytes + payload.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, payload.Length);
        payload.CopyTo(frame, GreetdProtocol.LengthPrefixBytes);
        return frame;
    }

    internal static string Json(ReadOnlySpan<byte> frame) =>
        Encoding.UTF8.GetString(frame[GreetdProtocol.LengthPrefixBytes..]);
}
