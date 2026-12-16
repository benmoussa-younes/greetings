// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal static class GdmManagerProperties
{
    internal const string Interface = "org.gnome.DisplayManager.Manager";

    internal const string Version = "51.2";

    internal const string VersionName = "Version";

    internal static string? Get(string interfaceName, string property)
    {
        ArgumentNullException.ThrowIfNull(interfaceName);
        ArgumentNullException.ThrowIfNull(property);

        return interfaceName == Interface && property == VersionName ? Version : null;
    }

    internal static IReadOnlyDictionary<string, string> GetAll(string interfaceName)
    {
        ArgumentNullException.ThrowIfNull(interfaceName);

        return interfaceName == Interface
            ? new Dictionary<string, string>(StringComparer.Ordinal) { [VersionName] = Version }
            : new Dictionary<string, string>(StringComparer.Ordinal);
    }
}
