// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.Core.Adapters;

namespace Greetings.Core.Tests.Adapters;

public sealed class CommandLineTests
{
    [Fact]
    public void Plain_arguments_are_split_on_spaces()
    {
        Assert.Equal(["a", "b", "c"], CommandLine.Split("a b  c"));
    }

    [Fact]
    public void A_double_quoted_argument_keeps_its_spaces()
    {
        Assert.Equal(["prog", "two words"], CommandLine.Split("prog \"two words\""));
    }

    [Fact]
    public void An_empty_quoted_argument_is_kept()
    {
        Assert.Equal(["prog", ""], CommandLine.Split("prog \"\""));
    }

    [Fact]
    public void A_backslash_escapes_the_next_character_outside_quotes()
    {
        Assert.Equal(["a b"], CommandLine.Split("a\\ b"));
    }

    [Fact]
    public void An_unbalanced_quote_still_yields_the_tokens()
    {
        Assert.Equal(["prog", "rest"], CommandLine.Split("prog \"rest"));
    }

    [Fact]
    public void An_empty_line_yields_nothing()
    {
        Assert.Empty(CommandLine.Split("   "));
    }
}
