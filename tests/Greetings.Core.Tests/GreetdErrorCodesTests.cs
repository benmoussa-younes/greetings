// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.Core.Greetd;

namespace Greetings.Core.Tests;

public sealed class GreetdErrorCodesTests
{
    [Fact]
    public void Every_error_code_names_its_area_and_its_state()
    {
        var codes = typeof(GreetdErrorCodes)
            .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .Select(field => (string)field.GetValue(null)!)
            .ToArray();

        Assert.NotEmpty(codes);
        Assert.All(codes, code =>
        {
            Assert.StartsWith("greetd.", code, StringComparison.Ordinal);
            Assert.Matches("^greetd\\.[a-z][a-z0-9_]*$", code);
        });
        Assert.Equal(codes.Length, codes.Distinct(StringComparer.Ordinal).Count());
    }
}
