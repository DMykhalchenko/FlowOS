using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using Xunit;
using DomainEvents = FlowOS.Modules.Practitioner.Domain.Events;

namespace FlowOS.Tests.Unit.Practitioner.Domain;

public sealed class StudioCollaborationTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly PlatformActorId Actor = PlatformActorId.New();
    private static readonly PractitionerProfileId ProfileId = PractitionerProfileId.New();

    [Fact]
    public void Invite_CreatesCollaborationInInvitedStatus()
    {
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId);

        Assert.Equal(CollaborationStatus.Invited, collab.Status);
        Assert.Equal(Tenant, collab.TenantId);
        Assert.Equal(Actor, collab.PractitionerActorId);
    }

    [Fact]
    public void Invite_EmitsCollaborationInvitedEvent()
    {
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId);

        Assert.Single(collab.DomainEvents.OfType<DomainEvents.CollaborationInvited>());
    }

    [Fact]
    public void Accept_TransitionsToActive()
    {
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId);

        collab.Accept();

        Assert.Equal(CollaborationStatus.Active, collab.Status);
    }

    [Fact]
    public void Accept_EmitsCollaborationActivatedEvent()
    {
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId);
        collab.Accept();

        Assert.Single(collab.DomainEvents.OfType<DomainEvents.CollaborationActivated>());
    }

    // #4456 — the host designation travels from Invite to the CollaborationActivated event untouched, so
    // the Web-layer outbox consumer can claim that specific placeholder row instead of creating a duplicate.
    [Fact]
    public void Invite_WithTargetStudioInstructorId_CarriesItOntoTheAggregate()
    {
        var targetId = Guid.NewGuid();

        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId, targetId);

        Assert.Equal(targetId, collab.TargetStudioInstructorId);
    }

    [Fact]
    public void Invite_WithoutTargetStudioInstructorId_LeavesItNull()
    {
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId);

        Assert.Null(collab.TargetStudioInstructorId);
    }

    [Fact]
    public void Accept_WithDesignatedTarget_CarriesItOntoCollaborationActivated()
    {
        var targetId = Guid.NewGuid();
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId, targetId);

        collab.Accept();

        var evt = Assert.Single(collab.DomainEvents.OfType<DomainEvents.CollaborationActivated>());
        Assert.Equal(targetId, evt.TargetStudioInstructorId);
    }

    [Fact]
    public void Accept_WithNoDesignatedTarget_CarriesNullOntoCollaborationActivated()
    {
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId);

        collab.Accept();

        var evt = Assert.Single(collab.DomainEvents.OfType<DomainEvents.CollaborationActivated>());
        Assert.Null(evt.TargetStudioInstructorId);
    }

    [Fact]
    public void Accept_WhenNotInvited_Throws()
    {
        var collab = CreateActiveCollaboration();

        var ex = Assert.Throws<InvalidOperationException>(collab.Accept);

        Assert.Equal("studio_collaboration.not_invited", ex.Message);
    }

    [Fact]
    public void Decline_TransitionsToDeclined()
    {
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId);

        collab.Decline();

        Assert.Equal(CollaborationStatus.Declined, collab.Status);
    }

    [Fact]
    public void Withdraw_TransitionsToWithdrawn()
    {
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId);

        collab.Withdraw();

        Assert.Equal(CollaborationStatus.Withdrawn, collab.Status);
    }

    [Fact]
    public void Pause_ActiveCollaboration_TransitionsToPaused()
    {
        var collab = CreateActiveCollaboration();

        collab.Pause();

        Assert.Equal(CollaborationStatus.Paused, collab.Status);
    }

    [Fact]
    public void Pause_WhenNotActive_Throws()
    {
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId);

        var ex = Assert.Throws<InvalidOperationException>(collab.Pause);

        Assert.Equal("studio_collaboration.not_active", ex.Message);
    }

    [Fact]
    public void Resume_PausedCollaboration_TransitionsToActive()
    {
        var collab = CreateActiveCollaboration();
        collab.Pause();

        collab.Resume();

        Assert.Equal(CollaborationStatus.Active, collab.Status);
    }

    [Fact]
    public void Resume_WhenNotPaused_Throws()
    {
        var collab = CreateActiveCollaboration();

        var ex = Assert.Throws<InvalidOperationException>(collab.Resume);

        Assert.Equal("studio_collaboration.not_paused", ex.Message);
    }

    [Fact]
    public void End_ActiveCollaboration_TransitionsToEnded()
    {
        var collab = CreateActiveCollaboration();

        collab.End("studio.closed");

        Assert.Equal(CollaborationStatus.Ended, collab.Status);
    }

    [Fact]
    public void End_EmitsCollaborationEndedEvent()
    {
        var collab = CreateActiveCollaboration();
        collab.End("studio.closed");

        var evt = Assert.Single(collab.DomainEvents.OfType<DomainEvents.CollaborationEnded>());
        Assert.Equal("studio.closed", evt.ReasonCode);
    }

    [Fact]
    public void End_AlreadyEnded_Throws()
    {
        var collab = CreateActiveCollaboration();
        collab.End("studio.closed");

        var ex = Assert.Throws<InvalidOperationException>(() => collab.End("studio.closed"));

        Assert.Equal("studio_collaboration.already_terminal", ex.Message);
    }

    [Fact]
    public void End_DoesNotAffectPractitionerProfile_PortabilityInvariant()
    {
        // Ending a collaboration leaves the practitioner actor ID unchanged —
        // the platform identity is not owned by the studio.
        var collab = CreateActiveCollaboration();

        collab.End("studio.closed");

        Assert.Equal(Actor, collab.PractitionerActorId);
    }

    [Fact]
    public void GrantPoruka_OnActiveCollaboration_SetsFlag()
    {
        var collab = CreateActiveCollaboration();

        collab.GrantPoruka(isEmergingTalent: true);

        Assert.True(collab.PorukaGranted);
    }

    [Fact]
    public void GrantPoruka_EmitsPorukaGrantedEvent()
    {
        var collab = CreateActiveCollaboration();

        collab.GrantPoruka(isEmergingTalent: true);

        var evt = Assert.Single(collab.DomainEvents.OfType<DomainEvents.PorukaGranted>());
        Assert.True(evt.IsEmergingTalent);
    }

    [Fact]
    public void GrantPoruka_WhenNotActive_Throws()
    {
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId);

        var ex = Assert.Throws<InvalidOperationException>(() => collab.GrantPoruka(false));

        Assert.Equal("studio_collaboration.not_active", ex.Message);
    }

    [Fact]
    public void GrantPoruka_Twice_Throws()
    {
        var collab = CreateActiveCollaboration();
        collab.GrantPoruka(false);

        var ex = Assert.Throws<InvalidOperationException>(() => collab.GrantPoruka(false));

        Assert.Equal("studio_collaboration.poruka_already_granted", ex.Message);
    }

    private static StudioCollaboration CreateActiveCollaboration()
    {
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId);
        collab.Accept();
        return collab;
    }
}
