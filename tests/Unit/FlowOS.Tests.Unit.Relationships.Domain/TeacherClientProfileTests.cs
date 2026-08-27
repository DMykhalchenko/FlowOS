using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

public sealed class TeacherClientProfileTests
{
    private static PlatformActorId AnActor() => PlatformActorId.New();

    [Fact]
    public void ProvisionOnFirstContact_SetsLabelAndCreatedAt()
    {
        var teacher = AnActor();
        var client = AnActor();
        var now = DateTimeOffset.UtcNow;

        var profile = TeacherClientProfile.ProvisionOnFirstContact(teacher, client, "Оля", now);

        Assert.Equal(teacher, profile.TeacherId);
        Assert.Equal(teacher, profile.ActorId);
        Assert.Equal(client, profile.ClientActorId);
        Assert.Equal("Оля", profile.DisplayLabel);
        Assert.Equal(now, profile.CreatedAtUtc);
        Assert.False(profile.Hidden);
    }

    [Fact]
    public void ProvisionOnFirstContact_NullLabel_IsAllowed()
    {
        var profile = TeacherClientProfile.ProvisionOnFirstContact(AnActor(), AnActor(), null, DateTimeOffset.UtcNow);

        Assert.Null(profile.DisplayLabel);
    }

    [Fact]
    public void ProvisionOnFirstContact_SelfAct_Throws()
    {
        var actor = AnActor();

        var ex = Assert.Throws<InvalidOperationException>(
            () => TeacherClientProfile.ProvisionOnFirstContact(actor, actor, "x", DateTimeOffset.UtcNow));

        Assert.Equal("relationships.self_act_forbidden", ex.Message);
    }

    // INV-REL-004 (DEC-097) — erasure scrubs the label; the profile row (and the act count it stands
    // for) persists, mirroring how Order ledgers survive Client.Erase.
    [Fact]
    public void ScrubOnClientDataErased_ClearsLabelOnly()
    {
        var profile = TeacherClientProfile.ProvisionOnFirstContact(AnActor(), AnActor(), "Оля", DateTimeOffset.UtcNow);

        profile.ScrubOnClientDataErased();

        Assert.Null(profile.DisplayLabel);
    }

    [Fact]
    public void SetHidden_EmitsEventOnChange()
    {
        var profile = TeacherClientProfile.ProvisionOnFirstContact(AnActor(), AnActor(), "Оля", DateTimeOffset.UtcNow);

        profile.SetHidden(true, DateTimeOffset.UtcNow);

        Assert.True(profile.Hidden);
        Assert.Single(profile.DomainEvents.OfType<TeacherClientVisibilityChanged>());
    }

    [Fact]
    public void SetHidden_SameValue_IsNoOp()
    {
        var profile = TeacherClientProfile.ProvisionOnFirstContact(AnActor(), AnActor(), "Оля", DateTimeOffset.UtcNow);

        profile.SetHidden(false, DateTimeOffset.UtcNow);

        Assert.Empty(profile.DomainEvents);
    }
}
