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
        var aliases = new Dictionary<string, int>(StringComparer.Ordinal);
        var readable = false;

        foreach (var directory in _waylandDirectories)
        {
            readable |= TryRead(directory, GreeterSessionKind.Wayland, sessions, names, aliases);
        }

        foreach (var directory in _x11Directories)
        {
            readable |= TryRead(directory, GreeterSessionKind.X11, sessions, names, aliases);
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
        HashSet<string> names,
        Dictionary<string, int> aliases)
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

            if (names.Contains(entry.Value.Name))
            {
                continue;
            }

            var alias = AliasKey(kind, entry.Value.Command, entry.Value.DesktopNames);
            if (aliases.TryGetValue(alias, out var existingIndex))
            {
                var existing = sessions[existingIndex];
                if (PreferNewName(entry.Value.Name, existing.Name))
                {
                    names.Remove(existing.Name);
                    names.Add(entry.Value.Name);
                    sessions[existingIndex] = new GreeterSession(entry.Value.Name, entry.Value.Command, kind, file, entry.Value.DesktopNames);
                }

                continue;
            }

            names.Add(entry.Value.Name);
            aliases[alias] = sessions.Count;
            sessions.Add(new GreeterSession(entry.Value.Name, entry.Value.Command, kind, file, entry.Value.DesktopNames));
        }

        return true;
    }

    private static bool PreferNewName(string candidate, string current) =>
        candidate.Length < current.Length
        || (candidate.Length == current.Length && string.CompareOrdinal(candidate, current) < 0);

    private static string AliasKey(GreeterSessionKind kind, IReadOnlyList<string> command, string desktopNames)
    {
        var builder = new System.Text.StringBuilder();
        builder.Append((int)kind).Append('\0').Append(desktopNames);
        foreach (var argument in command)
        {
            builder.Append('\0').Append(argument);
        }

        return builder.ToString();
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
