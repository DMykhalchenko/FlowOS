// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

// #6139 — DiscoverySlotFeedItemDto used to feed the teacher's own element straight into AccentElement
// (component-canon §6 is explicit that the row's accent is the CLASS's discipline), which FlowCard then
// also used for the avatar's nebula — conflating two subjects avatar-nebula-ring.md keeps separate. This
// locks the record's own IFeedItem mapping: AccentElement reads AccentElementSlug (the class), never
// InstructorElement (the teacher), and the two may legitimately disagree.
public sealed class DiscoverySlotFeedItemAccentSeparationTests
{
    private static DiscoverySlotFeedItemDto Row(string? accentElementSlug, string? instructorElement) => new(
        Guid.NewGuid(), "Ранкова Хатха", DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddHours(2),
        "Простір Ко", "prostir-ko", "Олена", CapacityTotal: 10,
        AccentElementSlug: accentElementSlug, InstructorElement: instructorElement, InstructorAvatarRef: null);

    [Fact]
    public void AccentElement_ReadsTheClasssOwnElement_NotTheInstructors()
    {
        var row = Row(accentElementSlug: "fire", instructorElement: "water");

        Assert.Equal("fire", ((IFeedItem)row).AccentElement);
        Assert.Equal("water", ((IFeedItem)row).InstructorElement);
    }

    [Fact]
    public void AccentElementAndInstructorElement_MayDisagree()
    {
        // A teacher whose own declared discipline (water) differs from the class they are teaching right
        // now (fire) is exactly the case the bug report described — the row must not collapse the two.
        var row = Row(accentElementSlug: "fire", instructorElement: "water");

        Assert.NotEqual(((IFeedItem)row).AccentElement, ((IFeedItem)row).InstructorElement);
    }
}
