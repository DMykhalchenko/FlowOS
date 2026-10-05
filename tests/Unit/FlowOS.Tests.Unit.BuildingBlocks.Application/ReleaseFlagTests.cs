// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Application;

public class ReleaseFlagTests
{
    [Fact]
    public void ConfigKey_RewritesDotsToSectionSeparators()
    {
        var flag = new ReleaseFlag(
            name: "Release.Scheduling.RecurringSlots",
            owner: "platform",
            removalDeadline: new DateOnly(2099, 1, 1),
            purpose: "recurring slot editing");

        Assert.Equal("Release:Scheduling:RecurringSlots", flag.ConfigKey);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Scheduling.RecurringSlots")]        // missing the Release. prefix
    [InlineData("Release.RecurringSlots")]           // missing the area segment
    [InlineData("Release.Scheduling.Recurring.Slots")] // too many segments
    [InlineData("Release.Scheduling.Recurring Slots")] // whitespace in a segment
    [InlineData("ExternalCapability.Telegram")]      // a different gate's convention
    public void Ctor_RejectsNameThatIsNotReleaseAreaBehaviour(string name)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new ReleaseFlag(
            name: name,
            owner: "platform",
            removalDeadline: new DateOnly(2099, 1, 1),
            purpose: "x"));

        Assert.Equal("release.flag.name_invalid", ex.Message);
    }

    [Fact]
    public void Ctor_RequiresAnOwner()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new ReleaseFlag(
            name: "Release.Scheduling.RecurringSlots",
            owner: "   ",
            removalDeadline: new DateOnly(2099, 1, 1),
            purpose: "x"));

        Assert.Equal("release.flag.owner_required", ex.Message);
    }

    [Fact]
    public void Ctor_RequiresAPurpose()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new ReleaseFlag(
            name: "Release.Scheduling.RecurringSlots",
            owner: "platform",
            removalDeadline: new DateOnly(2099, 1, 1),
            purpose: ""));

        Assert.Equal("release.flag.purpose_required", ex.Message);
    }
}
