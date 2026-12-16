// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.Core.Adapters;

namespace Greetings.Core.Tests.Adapters;

public sealed class PasswdParserTests
{
    private const string Fixture = """
root:x:0:0:root:/root:/bin/bash
daemon:x:1:1:daemon:/usr/sbin:/usr/sbin/nologin
younes:x:1000:1000:Younes:/srv/accounts/alice:/bin/bash
greetings:x:995:995:Greeter:/var/lib/greetings:/usr/sbin/nologin
container:x:1500:1500::/srv/accounts/container:/bin/sh
nobody:x:65534:65534:nobody:/nonexistent:/usr/sbin/nologin
broken:x:notanumber:1000::/srv/accounts/broken:/bin/bash
short:x:1001
""";

    [Fact]
    public void The_first_gecos_field_is_the_display_name()
    {
        var users = PasswdParser.Read("younes:x:1000:1000:Younes BENMOUSSA,Work,,:/srv/accounts/alice:/bin/bash\ncontainer:x:1500:1500::/srv/accounts/container:/bin/sh\n");

        Assert.Equal(["Younes BENMOUSSA", "container"], users.Select(user => user.DisplayName));
    }

    [Fact]
    public void Only_interactive_human_accounts_are_listed()
    {
        var users = PasswdParser.Read(Fixture);

        Assert.Equal(["younes", "container"], users.Select(user => user.Name));
        Assert.Equal([1000u, 1500u], users.Select(user => user.Uid));
    }

    [Fact]
    public void The_system_account_of_the_greeter_is_never_offered()
    {
        var users = PasswdParser.Read("greetings:x:995:995:Greeter:/var/lib/greetings:/usr/sbin/nologin\n");

        Assert.Empty(users);
    }

    [Fact]
    public void A_record_with_the_wrong_field_count_is_ignored()
    {
        Assert.Empty(PasswdParser.Read("short:x:1001\n"));
    }

    [Fact]
    public void A_non_numeric_uid_is_ignored()
    {
        Assert.Empty(PasswdParser.Read("broken:x:notanumber:1000::/srv/accounts/broken:/bin/bash\n"));
    }

    [Fact]
    public void An_account_name_with_a_slash_is_refused()
    {
        Assert.Empty(PasswdParser.Read("../root:x:1000:1000::/srv/accounts/x:/bin/bash\n"));
    }

    [Fact]
    public void A_windows_line_ending_does_not_hide_the_account()
    {
        var users = PasswdParser.Read("younes:x:1000:1000::/srv/accounts/alice:/bin/bash\r\n");

        Assert.Single(users);
    }

    [Fact]
    public void An_empty_document_lists_nobody()
    {
        Assert.Empty(PasswdParser.Read(string.Empty));
    }
}
