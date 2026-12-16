// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Platform.Linux;
using Core.Results;
using Greetings.Core.Models;

namespace Greetings.Core.Adapters;

public sealed class DesktopSessionDirectory : ISessionDirectory
{
    public const string WaylandDirectory = "/usr/share/wayland-sessions";

    public const string X11Directory = "/usr/share/xsessions";

    private readonly IReadOnlyList<string> _waylandDirectories;
    private readonly IReadOnlyList<string> _x11Directories;
    private readonly TextFileStore _store;

    public DesktopSessionDirectory(
        IReadOnlyList<string>? waylandDirectories = null,
        IReadOnlyList<string>? x11Directories = null,
        long maximumBytes = 262_144)
    {
        _waylandDirectories = waylandDirectories ?? [WaylandDirectory];
        _x11Directories = x11Directories ?? [X11Directory];
        _store = new TextFileStore(maximumBytes);
    }

    public Result<IReadOnlyList<GreeterSession>> Read()
    {
        var sessions = new List<GreeterSession>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        var readable = false;

        foreach (var directory in _waylandDirectories)
        {
            readable |= TryRead(directory, GreeterSessionKind.Wayland, sessions, names);
        }

        foreach (var directory in _x11Directories)
        {
            readable |= TryRead(directory, GreeterSessionKind.X11, sessions, names);
        }

        if (!readable)
        {
            return Result<IReadOnlyList<GreeterSession>>.Failure(new CoreError(
                SessionErrorCodes.Unreadable,
                "No session directory could be read."));
        }

        sessions.Sort((left, right) =>
        {
            var byKind = left.Kind.CompareTo(right.Kind);
            return byKind != 0 ? byKind : string.CompareOrdinal(left.Name, right.Name);
        });

        return Result<IReadOnlyList<GreeterSession>>.Success(sessions);
    }

    private bool TryRead(
        string directory,
        GreeterSessionKind kind,
        List<GreeterSession> sessions,
        HashSet<string> names)
    {
        if (!Directory.Exists(directory))
        {
            return false;
        }

        string[] files;
        try
        {
            files = Directory.GetFiles(directory, "*.desktop");
        }
        catch (Exception exception) when (IsBoundaryFailure(exception))
        {
            return false;
        }

        Array.Sort(files, StringComparer.Ordinal);
        foreach (var file in files)
        {
            var text = ReadText(file);
            if (text is null)
            {
                continue;
            }

            var entry = DesktopEntryParser.Read(text, file);
            if (entry.TryGetError(out _) || entry.Value is null)
            {
                continue;
            }

            if (names.Add(entry.Value.Name))
            {
                sessions.Add(new GreeterSession(entry.Value.Name, entry.Value.Command, kind, file, entry.Value.DesktopNames));
            }
        }

        return true;
    }

    private string? ReadText(string file)
    {
        var noFollow = _store.ReadNoFollow(file);
        if (noFollow.TryGetValue(out var document))
        {
            return document.Text;
        }

        var followed = _store.Read(file);
        return followed.TryGetValue(out var resolved) ? resolved.Text : null;
    }

    private static bool IsBoundaryFailure(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;
}
