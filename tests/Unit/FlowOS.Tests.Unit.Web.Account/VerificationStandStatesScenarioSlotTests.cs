// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Seeding;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #11067 — the scenario finds a slot again by title only while it is upcoming, so a slot that has started is created anew a few days further on. Two specs at the same hour (one instructor,
// or one hall) therefore meet on the same date sooner or later and the availability guard refuses the second, which cut the rest of the scenario on every boot after it (staging, 20.11).
public sealed class VerificationStandStatesScenarioSlotTests
{
    private static readonly int[] HoursOtherScenariosKeep = [9, 18];

    [Fact]
    public void EverySlotSpec_HasItsOwnHour()
    {
        var hours = VerificationStandStatesScenario.SlotHoursLocal;

        Assert.Equal(hours.Count, hours.Distinct().Count());
    }

    [Fact]
    public void NoSlotSpec_TakesAnHourTheOtherStandScenariosKeep()
    {
        Assert.DoesNotContain(VerificationStandStatesScenario.SlotHoursLocal, HoursOtherScenariosKeep.Contains);
    }
}
