// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;
using System.Xml.Linq;

namespace Greetings.Daemon.Tests;

[SupportedOSPlatform("linux")]
public sealed class GdmPolicyTests
{
    [Fact]
    public void The_system_policy_grants_only_the_display_manager_name_and_lock_screen_calls()
    {
        var document = XDocument.Load(RepoFile("packaging/dbus/org.gnome.DisplayManager.conf"));
        var root = Assert.IsType<XElement>(document.Root);
        Assert.Equal("busconfig", root.Name.LocalName);

        var policies = root.Elements().ToList();
        Assert.All(policies, policy => Assert.Equal("policy", policy.Name.LocalName));
        Assert.Equal(2, policies.Count);

        var rootPolicy = Assert.Single(policies, policy => (string?)policy.Attribute("user") == "root");
        Assert.Equal(["user"], rootPolicy.Attributes().Select(attribute => attribute.Name.LocalName).ToArray());
        var ownRule = Assert.Single(rootPolicy.Elements());
        Assert.Equal("allow", ownRule.Name.LocalName);
        Assert.Equal(
            $"own={GdmManagerService.Destination}",
            string.Join("|", ownRule.Attributes().Select(attribute => $"{attribute.Name.LocalName}={attribute.Value}")));

        var defaultPolicy = Assert.Single(policies, policy => (string?)policy.Attribute("context") == "default");
        Assert.Equal(["context"], defaultPolicy.Attributes().Select(attribute => attribute.Name.LocalName).ToArray());
        var expected = new HashSet<string>
        {
            Rule("allow", "send_destination", GdmManagerService.Destination, "send_path", GdmManagerService.ManagerPath, "send_interface", "org.gnome.DisplayManager.Manager", "send_member", "OpenReauthenticationChannel"),
            Rule("allow", "send_destination", GdmManagerService.Destination, "send_path", GdmManagerService.ManagerPath, "send_interface", "org.gnome.DisplayManager.Manager", "send_member", "RegisterSession"),
            Rule("allow", "send_destination", GdmManagerService.Destination, "send_path", GdmManagerService.ManagerPath, "send_interface", "org.gnome.DisplayManager.Manager", "send_member", "RegisterDisplay"),
            Rule("allow", "send_destination", GdmManagerService.Destination, "send_path", GdmManagerService.ManagerPath, "send_interface", "org.freedesktop.DBus.Properties", "send_member", "Get"),
            Rule("allow", "send_destination", GdmManagerService.Destination, "send_path", GdmManagerService.ManagerPath, "send_interface", "org.freedesktop.DBus.Properties", "send_member", "GetAll"),
            Rule("allow", "send_destination", GdmManagerService.Destination, "send_path", GdmManagerService.LocalDisplayFactoryPath, "send_interface", GdmManagerService.LocalDisplayFactoryInterface, "send_member", "CreateTransientDisplay"),
        };
        var actual = defaultPolicy.Elements().Select(rule => Rule(rule.Name.LocalName, rule)).ToHashSet();
        Assert.Equal(6, defaultPolicy.Elements().Count());
        Assert.True(expected.SetEquals(actual));

        foreach (var rule in root.Elements().SelectMany(policy => policy.Elements()))
        {
            foreach (var attribute in rule.Attributes())
            {
                Assert.NotEqual("*", attribute.Value);
            }
        }
    }

    private static string Rule(string name, XElement element) =>
        Rule(name, element.Attributes().SelectMany(attribute => new[] { attribute.Name.LocalName, attribute.Value }).ToArray());

    private static string Rule(string name, params string[] pairs)
    {
        var fields = new List<string> { name };
        var attributes = new List<string>();
        for (var index = 0; index + 1 < pairs.Length; index += 2)
        {
            attributes.Add($"{pairs[index]}={pairs[index + 1]}");
        }

        attributes.Sort(StringComparer.Ordinal);
        fields.AddRange(attributes);
        return string.Join("|", fields);
    }

    private static string RepoFile(string relative)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, relative);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException(relative);
    }
}
