// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Reflection;

namespace Greetings.Daemon.Tests;

public sealed class LibGioTests
{
    [Fact]
    public void The_variant_string_read_declares_its_length_out_pointer()
    {
        var method = typeof(LibGio).GetMethod("VariantGetString", BindingFlags.NonPublic | BindingFlags.Static);

        Assert.NotNull(method);
        Assert.Equal(2, method.GetParameters().Length);
        Assert.Equal(typeof(IntPtr), method.ReturnType);
    }

    [Fact]
    public void The_connection_close_declares_all_four_native_arguments()
    {
        var method = typeof(LibGio).GetMethod("ConnectionClose", BindingFlags.NonPublic | BindingFlags.Static);

        Assert.NotNull(method);
        Assert.Equal(4, method.GetParameters().Length);
        Assert.Equal(typeof(void), method.ReturnType);
    }

    [Fact]
    public void A_variant_string_round_trips_with_a_null_length_pointer()
    {
        var value = LibGio.VariantNewString("hello");
        try
        {
            Assert.Equal("hello", LibGio.Text(LibGio.VariantGetString(value, IntPtr.Zero)));
        }
        finally
        {
            LibGio.VariantUnref(value);
        }
    }
}
