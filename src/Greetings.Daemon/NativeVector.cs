// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal sealed class NativeVector : IDisposable
{
    private readonly List<IntPtr> _strings = [];
    private readonly IntPtr _block;
    private readonly int _count;

    private NativeVector(IntPtr block, int count)
    {
        _block = block;
        _count = count;
    }

    internal static NativeVector Create(IReadOnlyList<string> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        var block = Marshal.AllocHGlobal(IntPtr.Size * (values.Count + 1));
        var vector = new NativeVector(block, values.Count);
        try
        {
            var pointers = new IntPtr[values.Count + 1];
            for (var index = 0; index < values.Count; index++)
            {
                var pointer = Marshal.StringToHGlobalAnsi(values[index]);
                vector._strings.Add(pointer);
                pointers[index] = pointer;
            }

            pointers[^1] = IntPtr.Zero;
            Marshal.Copy(pointers, 0, block, pointers.Length);
            return vector;
        }
        catch (OutOfMemoryException)
        {
            vector.Dispose();
            throw;
        }
    }

    internal IntPtr Pointer => _block;

    internal int Count => _count;

    public void Dispose()
    {
        foreach (var pointer in _strings)
        {
            Marshal.FreeHGlobal(pointer);
        }

        _strings.Clear();
        Marshal.FreeHGlobal(_block);
    }
}
