// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal static class DrmControl
{
    internal static bool TryDropMaster(int descriptor) => DropMaster(descriptor) == 0;

    internal static bool TrySetMaster(int descriptor) => SetMaster(descriptor) == 0;

    [DllImport("libdrm.so.2", EntryPoint = "drmSetMaster")]
    private static extern int SetMaster(int descriptor);

    [DllImport("libdrm.so.2", EntryPoint = "drmDropMaster")]
    private static extern int DropMaster(int descriptor);
}
