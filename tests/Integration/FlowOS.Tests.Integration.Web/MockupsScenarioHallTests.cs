// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Seeding;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #7798 — a class in the mockups week sits in a hall, and a hall holds a number of people (INV-SCH-HALL-001). The seed puts
// a class that already happened through one route and a class still ahead through another, so WHICH route a class takes
// depends on the weekday and the hour the seed runs. The past route knows no online format: it always sits a class in a
// hall, and the online class of 30 seats was recorded as 30 in a hall of 14 on every Friday after 08:00 Kyiv — the whole seed
// failed, red main and red PRs that had not touched it. These read the data, not the clock, so they hold on every day of
// the week and need no container.
public sealed class MockupsScenarioHallTests
{
    [Fact]
    public void EveryClassInAHall_DeclaresNoMoreSeatsThanTheHallHolds()
    {
        var inHalls = MockupsScenario.HallBoundClasses.ToArray();
        Assert.NotEmpty(inHalls);

        var over = inHalls
            .Where(c => c.Capacity > c.HallCapacity)
            .Select(c => $"«{c.Title}»: {c.Capacity} seats in a hall of {c.HallCapacity}")
            .ToArray();

        Assert.True(over.Length == 0, "A class declares more seats than its hall holds:\n" + string.Join('\n', over));
    }

    [Theory]
    [InlineData(30, 0, 14)]
    [InlineData(14, 0, 14)]
    [InlineData(12, 0, 12)]
    [InlineData(30, 1, 8)]
    [InlineData(4, 1, 4)]
    public void APastClass_IsRecordedWithNoMoreSeatsThanItsHall(int declared, int hall, int expected) =>
        Assert.Equal(expected, MockupsScenario.SeatsInHall(declared, hall));
}
