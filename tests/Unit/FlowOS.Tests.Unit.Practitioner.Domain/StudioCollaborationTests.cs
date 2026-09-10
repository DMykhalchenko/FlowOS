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

        collab.End("studio.closed", AsPractitioner);

        Assert.Equal(CollaborationStatus.Ended, collab.Status);
    }

    [Fact]
    public void End_EmitsCollaborationEndedEvent()
    {
        var collab = CreateActiveCollaboration();
        collab.End("studio.closed", AsPractitioner);

        var evt = Assert.Single(collab.DomainEvents.OfType<DomainEvents.CollaborationEnded>());
        Assert.Equal("studio.closed", evt.ReasonCode);
    }

    [Fact]
    public void End_AlreadyEnded_Throws()
    {
        var collab = CreateActiveCollaboration();
        collab.End("studio.closed", AsPractitioner);

        var ex = Assert.Throws<InvalidOperationException>(() => collab.End("studio.closed", AsPractitioner));

        Assert.Equal("studio_collaboration.already_terminal", ex.Message);
    }

    [Fact]
    public void End_DoesNotAffectPractitionerProfile_PortabilityInvariant()
    {
        // Ending a collaboration leaves the practitioner actor ID unchanged —
        // the platform identity is not owned by the studio.
        var collab = CreateActiveCollaboration();

        collab.End("studio.closed", AsPractitioner);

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

    // #5505 — either party may end; a caller who is neither is refused.
    [Fact]
    public void End_ByStudio_TransitionsToEnded()
    {
        var collab = CreateActiveCollaboration();

        collab.End("collaboration_end.by_mutual_agreement", AsStudio);

        Assert.Equal(CollaborationStatus.Ended, collab.Status);
    }

    [Fact]
    public void End_RecordsWhichPartyEndedIt()
    {
        var byStudio = CreateActiveCollaboration();
        byStudio.End("studio.closed", AsStudio);
        var studioEvent = Assert.Single(byStudio.DomainEvents.OfType<DomainEvents.CollaborationEnded>());
        Assert.Equal(CollaborationPartyRole.Studio, studioEvent.EndedBy);

        var byPractitioner = CreateActiveCollaboration();
        byPractitioner.End("studio.closed", AsPractitioner);
        var practitionerEvent = Assert.Single(byPractitioner.DomainEvents.OfType<DomainEvents.CollaborationEnded>());
        Assert.Equal(CollaborationPartyRole.Practitioner, practitionerEvent.EndedBy);
    }

    [Fact]
    public void End_ByAnotherStudio_Throws()
    {
        var collab = CreateActiveCollaboration();
        var otherStudio = CollaborationParty.Studio(new TenantId(Guid.NewGuid()));

        var ex = Assert.Throws<InvalidOperationException>(() => collab.End("studio.closed", otherStudio));

        Assert.Equal("studio_collaboration.not_a_party", ex.Message);
        Assert.Equal(CollaborationStatus.Active, collab.Status);
    }

    [Fact]
    public void End_ByAnotherPractitioner_Throws()
    {
        var collab = CreateActiveCollaboration();
        var stranger = CollaborationParty.Practitioner(PlatformActorId.New());

        var ex = Assert.Throws<InvalidOperationException>(() => collab.End("studio.closed", stranger));

        Assert.Equal("studio_collaboration.not_a_party", ex.Message);
        Assert.Equal(CollaborationStatus.Active, collab.Status);
    }

    // A signed-in caller who holds neither identity — no actor claim, no administered tenant — is the
    // shape a bare `RequireAuthorization()` endpoint used to let through with nothing but a guid.
    [Fact]
    public void End_ByNobody_Throws()
    {
        var collab = CreateActiveCollaboration();

        var ex = Assert.Throws<InvalidOperationException>(
            () => collab.End("studio.closed", CollaborationParty.Caller(null, null)));

        Assert.Equal("studio_collaboration.not_a_party", ex.Message);
    }

    // The party check runs BEFORE the reason-code check: who is asking decides whether the request is
    // theirs to make at all, so a stranger must not be able to tell an empty reason from a valid one.
    [Fact]
    public void End_ByNonParty_WithBlankReason_RefusesOnTheParty()
    {
        var collab = CreateActiveCollaboration();
        var stranger = CollaborationParty.Practitioner(PlatformActorId.New());

        var ex = Assert.Throws<InvalidOperationException>(() => collab.End("  ", stranger));

        Assert.Equal("studio_collaboration.not_a_party", ex.Message);
    }

    // #5505 — Unknown is reserved for an outbox row written before EndedBy existed; the domain never
    // produces it, and an ordinal enum's 0 is what a missing JSON member deserializes to.
    [Fact]
    public void End_NeverRecordsUnknown()
    {
        var collab = CreateActiveCollaboration();

        collab.End("studio.closed", AsStudio);

        var evt = Assert.Single(collab.DomainEvents.OfType<DomainEvents.CollaborationEnded>());
        Assert.NotEqual(CollaborationPartyRole.Unknown, evt.EndedBy);
        Assert.Equal(0, (int)CollaborationPartyRole.Unknown);
    }

    // One person can hold both identities — a practitioner who also hosts the studio. They end as the
    // practitioner, the identity the collaboration is about.
    [Fact]
    public void End_ByBothIdentities_RecordsPractitioner()
    {
        var collab = CreateActiveCollaboration();

        collab.End("studio.closed", CollaborationParty.Caller(Actor, Tenant));

        var evt = Assert.Single(collab.DomainEvents.OfType<DomainEvents.CollaborationEnded>());
        Assert.Equal(CollaborationPartyRole.Practitioner, evt.EndedBy);
    }

    private static readonly CollaborationParty AsPractitioner = CollaborationParty.Practitioner(Actor);
    private static readonly CollaborationParty AsStudio = CollaborationParty.Studio(Tenant);

    private static StudioCollaboration CreateActiveCollaboration()
    {
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId);
        collab.Accept();
        return collab;
    }
}
