// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;

namespace Greetings.Daemon.Tests;

[SupportedOSPlatform("linux")]
public sealed class GdmManagerPropertiesTests
{
    [Fact]
    public void The_manager_version_is_served_for_the_shells_can_lock_check()
    {
        Assert.Equal("org.gnome.DisplayManager.Manager", GdmManagerProperties.Interface);
        Assert.Equal("51.2", GdmManagerProperties.Get("org.gnome.DisplayManager.Manager", "Version"));
        Assert.True(Newer("51.2", "3.5.91"));
    }

    [Fact]
    public void An_unknown_property_or_interface_has_no_value()
    {
        Assert.Null(GdmManagerProperties.Get("org.gnome.DisplayManager.Manager", "Name"));
        Assert.Null(GdmManagerProperties.Get("org.gnome.DisplayManager.Display", "Version"));
    }

    [Fact]
    public void The_manager_get_all_carries_the_version()
    {
        var all = GdmManagerProperties.GetAll("org.gnome.DisplayManager.Manager");

        Assert.Equal("51.2", all["Version"]);
        Assert.Empty(GdmManagerProperties.GetAll("org.gnome.DisplayManager.Display"));
    }

    private static bool Newer(string value, string reference)
    {
        var left = value.Split('.');
        var right = reference.Split('.');
        for (var index = 0; index < left.Length; index++)
        {
            var a = int.Parse(left[index], System.Globalization.CultureInfo.InvariantCulture);
            var b = int.Parse(right[index], System.Globalization.CultureInfo.InvariantCulture);
            if (a != b)
            {
                return a > b;
            }
        }

        return true;
    }
}
