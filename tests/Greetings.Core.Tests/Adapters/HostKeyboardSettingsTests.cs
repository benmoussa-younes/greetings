// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.Core.Adapters;

namespace Greetings.Core.Tests.Adapters;

public sealed class HostKeyboardSettingsTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "greetings-keyboard-" + Guid.NewGuid().ToString("N"));

    public HostKeyboardSettingsTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void The_layout_of_the_host_is_read()
    {
        var settings = Read(
            """
            # Ansible managed
            XKBMODEL="pc105"
            XKBLAYOUT="fr"
            XKBVARIANT=""
            XKBOPTIONS=""
            """);

        Assert.Equal("pc105", settings.Model);
        Assert.Equal("fr", settings.Layout);
        Assert.Equal(string.Empty, settings.Variant);
    }

    [Fact]
    public void A_variant_is_carried_when_present()
    {
        var settings = Read("XKBMODEL=\"pc105\"\nXKBLAYOUT=\"de\"\nXKBVARIANT=\"nodeadkeys\"\n");

        Assert.Equal(("pc105", "de", "nodeadkeys"), (settings.Model, settings.Layout, settings.Variant));
    }

    [Fact]
    public void A_missing_file_carries_no_layout()
    {
        var settings = HostKeyboardSettings.Read(Path.Combine(_directory, "absent")).Value;

        Assert.Equal(HostKeyboardSettings.None, settings);
    }

    [Fact]
    public void The_options_of_the_host_are_read()
    {
        var settings = Read("XKBOPTIONS=\"ctrl:nocaps,compose:menu\"\n");

        Assert.Equal("ctrl:nocaps,compose:menu", settings.Options);
    }

    [Theory]
    [InlineData("fr;rm -rf /")]
    [InlineData("\"")]
    [InlineData("a b")]
    public void An_unusable_layout_falls_back(string layout)
    {
        var settings = Read($"XKBLAYOUT=\"{layout}\"\n");

        Assert.Equal(string.Empty, settings.Layout);
    }

    private HostKeyboardSettings Read(string content)
    {
        var path = Path.Combine(_directory, "keyboard");
        File.WriteAllText(path, content);
        return HostKeyboardSettings.Read(path).Value;
    }
}
