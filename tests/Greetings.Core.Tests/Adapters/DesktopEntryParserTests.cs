// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.Core.Adapters;

namespace Greetings.Core.Tests.Adapters;

public sealed class DesktopEntryParserTests
{
    [Fact]
    public void A_session_file_yields_its_name_and_its_argv()
    {
        var entry = DesktopEntryParser.Read(
            """
            [Desktop Entry]
            Name=GNOME
            Exec=gnome-session
            Type=Application
            """,
            "gnome.desktop");

        Assert.True(entry.IsSuccess);
        Assert.NotNull(entry.Value);
        Assert.Equal("GNOME", entry.Value.Name);
        Assert.Equal(["gnome-session"], entry.Value.Command);
    }

    [Fact]
    public void The_desktop_names_are_carried_for_the_session_environment()
    {
        var entry = DesktopEntryParser.Read(
            """
            [Desktop Entry]
            Name=GNOME
            Exec=/usr/bin/gnome-session
            DesktopNames=GNOME
            """,
            "gnome.desktop");

        Assert.Equal("GNOME", entry.Value!.DesktopNames);
    }

    [Fact]
    public void A_quoted_argument_stays_one_argument()
    {
        var entry = DesktopEntryParser.Read(
            """
            [Desktop Entry]
            Name=KDE
            Exec=/usr/bin/startplasma-wayland --argument "two words"
            """,
            "plasma.desktop");

        Assert.Equal(["/usr/bin/startplasma-wayland", "--argument", "two words"], entry.Value!.Command);
    }

    [Fact]
    public void A_field_code_is_dropped_from_the_command()
    {
        var entry = DesktopEntryParser.Read(
            """
            [Desktop Entry]
            Name=Sway
            Exec=sway %f
            """,
            "sway.desktop");

        Assert.Equal(["sway"], entry.Value!.Command);
    }

    [Fact]
    public void A_literal_percent_sign_survives_the_field_code_pass()
    {
        var entry = DesktopEntryParser.Read(
            """
            [Desktop Entry]
            Name=Browser
            Exec=browser --title=100%%
            """,
            "browser.desktop");

        Assert.Equal(["browser", "--title=100%"], entry.Value!.Command);
    }

    [Theory]
    [InlineData("Hidden=true")]
    [InlineData("NoDisplay=true")]
    [InlineData("Type=Link")]
    public void A_file_that_must_not_be_offered_is_skipped(string line)
    {
        var entry = DesktopEntryParser.Read(
            $"""
            [Desktop Entry]
            Name=Hidden
            Exec=hidden
            {line}
            """,
            "hidden.desktop");

        Assert.True(entry.IsSuccess);
        Assert.Null(entry.Value);
    }

    [Fact]
    public void A_key_outside_the_desktop_entry_section_is_ignored()
    {
        var entry = DesktopEntryParser.Read(
            """
            [Desktop Action New]
            Name=Another name
            Exec=other

            [Desktop Entry]
            Name=Real
            Exec=real-session
            """,
            "real.desktop");

        Assert.Equal("Real", entry.Value!.Name);
    }

    [Fact]
    public void A_localised_name_does_not_replace_the_default_one()
    {
        var entry = DesktopEntryParser.Read(
            """
            [Desktop Entry]
            Name=Files
            Name[fr]=Fichiers
            Exec=files
            """,
            "files.desktop");

        Assert.Equal("Files", entry.Value!.Name);
    }

    [Fact]
    public void A_file_without_a_name_is_a_named_failure()
    {
        var entry = DesktopEntryParser.Read("[Desktop Entry]\nExec=only\n", "broken.desktop");

        Assert.True(entry.TryGetError(out var error));
        Assert.Equal(SessionErrorCodes.Malformed, error.Code);
    }

    [Fact]
    public void A_file_without_a_command_is_a_named_failure()
    {
        var entry = DesktopEntryParser.Read("[Desktop Entry]\nName=Only\n", "broken.desktop");

        Assert.True(entry.TryGetError(out var error));
        Assert.Equal(SessionErrorCodes.Malformed, error.Code);
    }

    [Fact]
    public void A_command_of_field_codes_only_is_a_named_failure()
    {
        var entry = DesktopEntryParser.Read("[Desktop Entry]\nName=Empty\nExec=%f\n", "empty.desktop");

        Assert.True(entry.TryGetError(out var error));
        Assert.Equal(SessionErrorCodes.Malformed, error.Code);
    }
}
