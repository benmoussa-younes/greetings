// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.App.Input;

namespace Greetings.App.Tests;

public sealed class InputDeviceFilterTests
{
    [Fact]
    public void A_device_without_pointer_capabilities_is_not_kept_open()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        File.WriteAllText(path, "not a pointer");
        try
        {
            var backend = new PointerBackend([path], () => null, action => action());
            backend.Initialize(new FakeScreen(), _ => { });

            Assert.Equal(0, OpenCount(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_device_without_keyboard_capabilities_is_not_kept_open()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        File.WriteAllText(path, "not a keyboard");
        try
        {
            var backend = new KeyboardBackend([path], () => null, action => action());
            backend.Initialize(new FakeScreen(), _ => { });

            Assert.Equal(0, OpenCount(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static int OpenCount(string path)
    {
        var count = 0;
        foreach (var descriptor in Directory.GetFiles("/proc/self/fd"))
        {
            string? target;
            try
            {
                target = new FileInfo(descriptor).LinkTarget;
            }
            catch (IOException)
            {
                continue;
            }

            if (target == path)
            {
                count += 1;
            }
        }

        return count;
    }
}
