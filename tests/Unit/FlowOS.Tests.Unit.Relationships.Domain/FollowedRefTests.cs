using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

public sealed class FollowedRefTests
{
    // #2705 — System.Text.Json enumerates every public member of a serialized type, including the
    // AsActor/AsStudio convenience accessors. Before [JsonIgnore], serializing either kind threw from
    // whichever accessor didn't match — crashing the outbox drain (and the Blazor circuit with it) on
    // every single follow/unfollow.
    [Fact]
    public void ActorRef_SerializesToJson_WithoutThrowing()
    {
        var actorRef = FollowedRef.ForActor(new PlatformActorId(Guid.NewGuid()));

        var json = JsonSerializer.Serialize(actorRef);

        Assert.Contains("\"Kind\":0", json);
    }

    [Fact]
    public void StudioRef_SerializesToJson_WithoutThrowing()
    {
        var studioRef = FollowedRef.ForStudio(new TenantId(Guid.NewGuid()));

        var json = JsonSerializer.Serialize(studioRef);

        Assert.Contains("\"Kind\":1", json);
    }

    [Fact]
    public void ActorRef_AsStudio_StillThrows()
    {
        var actorRef = FollowedRef.ForActor(new PlatformActorId(Guid.NewGuid()));

        Assert.Throws<InvalidOperationException>(() => actorRef.AsStudio);
    }

    [Fact]
    public void StudioRef_AsActor_StillThrows()
    {
        var studioRef = FollowedRef.ForStudio(new TenantId(Guid.NewGuid()));

        Assert.Throws<InvalidOperationException>(() => studioRef.AsActor);
    }
}
