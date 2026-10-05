// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Application;

// Lifecycle guards over the live catalogue (docs/process/feature-flags.md). These run against whatever
// ReleaseFlags.All actually holds, so declaring a flag opts it into every check below — above all, the
// removal-deadline guard, which fails the build once a flag outlives its deadline so it cannot decay into
// a dead mechanism.
public class ReleaseFlagRegistryTests
{
    [Fact]
    public void EveryFlagIsWellFormed()
    {
        // The ReleaseFlag constructor already rejects a malformed name/owner/purpose; enumerating All
        // here asserts that each declared flag was constructed (and so validated) rather than bypassed.
        Assert.All(ReleaseFlags.All, flag =>
        {
            Assert.False(string.IsNullOrWhiteSpace(flag.Name));
            Assert.False(string.IsNullOrWhiteSpace(flag.Owner));
            Assert.False(string.IsNullOrWhiteSpace(flag.Purpose));
            Assert.StartsWith("Release.", flag.Name);
        });
    }

    [Fact]
    public void FlagNamesAreUnique()
    {
        var names = ReleaseFlags.All.Select(f => f.Name).ToList();

        Assert.Equal(names.Count, names.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void NoFlagIsPastItsRemovalDeadline()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var overdue = ReleaseFlags.All
            .Where(f => f.RemovalDeadline < today)
            .Select(f => $"{f.Name} (deadline {f.RemovalDeadline:O}, owner {f.Owner})")
            .ToList();

        Assert.True(
            overdue.Count == 0,
            "A release flag is past its removal deadline and must be removed with its now-dead off-branch "
            + "(docs/process/feature-flags.md → Lifecycle, stage 3): " + string.Join("; ", overdue));
    }
}
