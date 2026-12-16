// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.Core.Branding;
using Greetings.Core.Greetd;

namespace Greetings.App;

internal static class SelfTest
{
    internal static int Run(TextWriter output)
    {
        var greetd = GreetdSelfTest.Run(output);
        if (greetd != 0)
        {
            return greetd;
        }

        var branding = BrandingSelfTest.Run(output);
        if (branding != 0)
        {
            return branding;
        }

        output.WriteLine("SELF-TEST PASS");
        return 0;
    }
}
