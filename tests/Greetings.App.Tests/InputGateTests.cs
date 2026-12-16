// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.App.Input;

namespace Greetings.App.Tests;

public sealed class InputGateTests
{
    [Fact]
    public void An_event_before_the_resume_is_dropped_and_an_event_at_it_is_kept()
    {
        var gate = new InputGate { ResumeAt = 0 };

        Assert.False(gate.Accepts(long.MinValue));
        Assert.True(gate.Accepts(0));
        Assert.True(gate.Accepts(1));
    }

    [Fact]
    public void Two_gates_do_not_share_their_resume_boundary()
    {
        var first = new InputGate { ResumeAt = 100 };
        var second = new InputGate { ResumeAt = 0 };

        Assert.False(first.Accepts(99));
        Assert.True(second.Accepts(99));
    }
}
