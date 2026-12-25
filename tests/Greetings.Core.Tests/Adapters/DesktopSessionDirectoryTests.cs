// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.Core.Adapters;
using Greetings.Core.Models;

namespace Greetings.Core.Tests.Adapters;

public sealed class DesktopSessionDirectoryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "greetings-sessions-" + Guid.NewGuid().ToString("N"));
    private readonly string _wayland;
    private readonly string _x11;

    public DesktopSessionDirectoryTests()
    {
        _wayland = Path.Combine(_root, "wayland-sessions");
        _x11 = Path.Combine(_root, "xsessions");
        Directory.CreateDirectory(_wayland);
        Directory.CreateDirectory(_x11);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void The_wayland_sessions_come_before_the_x11_sessions()
    {
        File.WriteAllText(Path.Combine(_x11, "xfce.desktop"), "[Desktop Entry]\nName=XFCE\nExec=xfce\n");
        File.WriteAllText(Path.Combine(_wayland, "sway.desktop"), "[Desktop Entry]\nName=Sway\nExec=sway\n");

        var sessions = new DesktopSessionDirectory([_wayland], [_x11]).Read();

        Assert.Equal(["Sway", "XFCE"], sessions.Value.Select(session => session.Name));
        Assert.Equal([GreeterSessionKind.Wayland, GreeterSessionKind.X11], sessions.Value.Select(session => session.Kind));
    }

    [Fact]
    public void A_hidden_session_is_not_offered()
    {
        File.WriteAllText(Path.Combine(_wayland, "hidden.desktop"), "[Desktop Entry]\nName=Hidden\nExec=hidden\nNoDisplay=true\n");
        File.WriteAllText(Path.Combine(_wayland, "shown.desktop"), "[Desktop Entry]\nName=Shown\nExec=shown\n");

        var sessions = new DesktopSessionDirectory([_wayland], []).Read();

        Assert.Equal("Shown", Assert.Single(sessions.Value).Name);
    }

    [Fact]
    public void A_malformed_file_does_not_hide_the_others()
    {
        File.WriteAllText(Path.Combine(_wayland, "broken.desktop"), "not a desktop entry");
        File.WriteAllText(Path.Combine(_wayland, "shown.desktop"), "[Desktop Entry]\nName=Shown\nExec=shown\n");

        var sessions = new DesktopSessionDirectory([_wayland], []).Read();

        Assert.Equal("Shown", Assert.Single(sessions.Value).Name);
    }

    [Fact]
    public void A_missing_session_directory_is_not_an_error_when_the_other_is_readable()
    {
        File.WriteAllText(Path.Combine(_wayland, "sway.desktop"), "[Desktop Entry]\nName=Sway\nExec=sway\n");

        var sessions = new DesktopSessionDirectory([_wayland, Path.Combine(_root, "absent")], []).Read();

        Assert.True(sessions.IsSuccess);
        Assert.Single(sessions.Value);
    }

    [Fact]
    public void Two_missing_session_directories_are_a_named_failure()
    {
        var sessions = new DesktopSessionDirectory(
            [Path.Combine(_root, "absent")],
            [Path.Combine(_root, "also-absent")]).Read();

        Assert.True(sessions.TryGetError(out var error));
        Assert.Equal(SessionErrorCodes.Unreadable, error.Code);
    }

    [Fact]
    public void A_symbolic_link_to_a_session_file_is_read()
    {
        var target = Path.Combine(_root, "sway.desktop");
        File.WriteAllText(target, "[Desktop Entry]\nName=Sway\nExec=sway\n");
        File.CreateSymbolicLink(Path.Combine(_wayland, "sway.desktop"), target);

        var sessions = new DesktopSessionDirectory([_wayland], []).Read();

        Assert.Equal("Sway", Assert.Single(sessions.Value).Name);
    }

    [Fact]
    public void A_session_offered_by_both_kinds_appears_once_under_wayland()
    {
        File.WriteAllText(Path.Combine(_wayland, "gnome.desktop"), "[Desktop Entry]\nName=GNOME\nExec=gnome\n");
        File.WriteAllText(Path.Combine(_x11, "gnome.desktop"), "[Desktop Entry]\nName=GNOME\nExec=gnome\n");

        var sessions = new DesktopSessionDirectory([_wayland], [_x11]).Read();

        var session = Assert.Single(sessions.Value);
        Assert.Equal(GreeterSessionKind.Wayland, session.Kind);
    }

    [Fact]
    public void Aliased_sessions_with_the_same_command_and_desktop_name_keep_the_shorter_name()
    {
        File.WriteAllText(
            Path.Combine(_wayland, "gnome.desktop"),
            "[Desktop Entry]\nName=GNOME\nExec=/usr/bin/gnome-session\nDesktopNames=GNOME\n");
        File.WriteAllText(
            Path.Combine(_wayland, "gnome-wayland.desktop"),
            "[Desktop Entry]\nName=GNOME on Wayland\nExec=/usr/bin/gnome-session\nDesktopNames=GNOME\n");
        File.WriteAllText(
            Path.Combine(_x11, "gnome-xorg.desktop"),
            "[Desktop Entry]\nName=GNOME on Xorg\nExec=/usr/bin/gnome-session\nDesktopNames=GNOME\n");

        var sessions = new DesktopSessionDirectory([_wayland], [_x11]).Read();

        Assert.Equal(["GNOME", "GNOME on Xorg"], sessions.Value.Select(session => session.Name));
        Assert.Equal([GreeterSessionKind.Wayland, GreeterSessionKind.X11], sessions.Value.Select(session => session.Kind));
    }

    [Fact]
    public void Sessions_with_the_same_command_but_different_desktop_names_stay_separate()
    {
        File.WriteAllText(
            Path.Combine(_wayland, "one.desktop"),
            "[Desktop Entry]\nName=One\nExec=gnome-session\nDesktopNames=GNOME\n");
        File.WriteAllText(
            Path.Combine(_wayland, "two.desktop"),
            "[Desktop Entry]\nName=Two\nExec=gnome-session\nDesktopNames=KDE\n");

        var sessions = new DesktopSessionDirectory([_wayland], []).Read();

        Assert.Equal(["One", "Two"], sessions.Value.Select(session => session.Name));
    }

    [Fact]
    public void The_sessions_are_sorted_by_name_inside_a_kind()
    {
        File.WriteAllText(Path.Combine(_wayland, "b.desktop"), "[Desktop Entry]\nName=Beta\nExec=b\n");
        File.WriteAllText(Path.Combine(_wayland, "a.desktop"), "[Desktop Entry]\nName=Alpha\nExec=a\n");

        var sessions = new DesktopSessionDirectory([_wayland], []).Read();

        Assert.Equal(["Alpha", "Beta"], sessions.Value.Select(session => session.Name));
    }
}
