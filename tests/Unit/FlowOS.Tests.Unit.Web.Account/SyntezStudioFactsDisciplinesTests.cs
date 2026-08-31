// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Studios;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #4754 — the studio-level welcomed-disciplines seed listed "Hot Yoga", which «Синтез» does not teach.
// This constant backs SetDisciplinesWelcomedCommand on first provisioning (SyntezStudioComposition), so a
// wrong entry here reaches every tenant that has not yet had the list filled — guard the exact set, not
// just its absence, so a future addition is a deliberate edit to this list rather than a silent drift.
public class SyntezStudioFactsDisciplinesTests
{
    [Fact]
    public void StudioDisciplinesWelcomed_IsExactlyWhatTheStudioTeaches()
    {
        Assert.Equal(["Hatha", "Meditation"], SyntezStudioFacts.StudioDisciplinesWelcomed);
    }

    [Fact]
    public void StudioDisciplinesWelcomed_DoesNotContainHotYoga()
    {
        Assert.DoesNotContain("Hot Yoga", SyntezStudioFacts.StudioDisciplinesWelcomed);
    }
}
