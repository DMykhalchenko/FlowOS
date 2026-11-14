// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Domain.Zoom;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Domain;

public sealed class ZoomParticipantEventTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 14, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Record_KeepsWhatItIsGiven_AndBelongsToAPersonNotATenant()
    {
        var host = PlatformActorId.New();

        var e = ZoomParticipantEvent.Record(host, "key", 8282, "uuid", ZoomParticipantEventKind.Left, "p-1", "r-1", Now, Now.AddSeconds(3));

        Assert.Equal(host, e.ActorId);
        Assert.IsAssignableFrom<IPlatformOwned>(e);
        Assert.Equal(ZoomParticipantEventKind.Left, e.Kind);
        Assert.Equal("r-1", e.RegistrantId);
    }

    [Theory]
    [InlineData("", 8282)]
    [InlineData("  ", 8282)]
    [InlineData("key", 0)]
    [InlineData("key", -5)]
    public void Record_RefusesAnEventWithoutAKeyOrAMeeting(string key, long meetingId)
    {
        Assert.Throws<InvalidOperationException>(() => ZoomParticipantEvent.Record(PlatformActorId.New(), key, meetingId, "u", ZoomParticipantEventKind.Joined, "p", null, Now, Now));
    }

    [Fact]
    public void ABlankRegistrant_IsKeptAsNone()
    {
        var e = ZoomParticipantEvent.Record(PlatformActorId.New(), "key", 1, "u", ZoomParticipantEventKind.Joined, "p", "  ", Now, Now);

        Assert.Null(e.RegistrantId);
    }
}
