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
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId, AsStudio);

        Assert.Equal(CollaborationStatus.Invited, collab.Status);
        Assert.Equal(Tenant, collab.TenantId);
        Assert.Equal(Actor, collab.PractitionerActorId);
    }

    [Fact]
    public void Invite_EmitsCollaborationInvitedEvent()
    {
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId, AsStudio);

        Assert.Single(collab.DomainEvents.OfType<DomainEvents.CollaborationInvited>());
    }

    [Fact]
    public void Invite_RecordsInvitedAt()
    {
        var before = DateTimeOffset.UtcNow;
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId, AsStudio);
        var after = DateTimeOffset.UtcNow;

        Assert.InRange(collab.InvitedAt, before, after);
    }

    [Fact]
    public void Accept_TransitionsToActive()
    {
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId, AsStudio);

        collab.Accept(AsPractitioner);

        Assert.Equal(CollaborationStatus.Active, collab.Status);
    }

    [Fact]
    public void Accept_EmitsCollaborationActivatedEvent()
    {
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId, AsStudio);
        collab.Accept(AsPractitioner);

        Assert.Single(collab.DomainEvents.OfType<DomainEvents.CollaborationActivated>());
    }

    // #4456 — the host designation travels from Invite to the CollaborationActivated event untouched, so
    // the Web-layer outbox consumer can claim that specific placeholder row instead of creating a duplicate.
    [Fact]
    public void Invite_WithTargetStudioInstructorId_CarriesItOntoTheAggregate()
    {
        var targetId = Guid.NewGuid();

        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId, AsStudio, targetId);

        Assert.Equal(targetId, collab.TargetStudioInstructorId);
    }

    [Fact]
    public void Invite_WithoutTargetStudioInstructorId_LeavesItNull()
    {
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId, AsStudio);

        Assert.Null(collab.TargetStudioInstructorId);
    }

    [Fact]
    public void Accept_WithDesignatedTarget_CarriesItOntoCollaborationActivated()
    {
        var targetId = Guid.NewGuid();
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId, AsStudio, targetId);

        collab.Accept(AsPractitioner);

        var evt = Assert.Single(collab.DomainEvents.OfType<DomainEvents.CollaborationActivated>());
        Assert.Equal(targetId, evt.TargetStudioInstructorId);
    }

    [Fact]
    public void Accept_WithNoDesignatedTarget_CarriesNullOntoCollaborationActivated()
    {
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId, AsStudio);

        collab.Accept(AsPractitioner);

        var evt = Assert.Single(collab.DomainEvents.OfType<DomainEvents.CollaborationActivated>());
        Assert.Null(evt.TargetStudioInstructorId);
    }

    [Fact]
    public void Accept_WhenNotInvited_Throws()
    {
        var collab = CreateActiveCollaboration();

        var ex = Assert.Throws<InvalidOperationException>(() => collab.Accept(AsPractitioner));

        Assert.Equal("studio_collaboration.not_invited", ex.Message);
    }

    [Fact]
    public void Decline_TransitionsToDeclined()
    {
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId, AsStudio);

        collab.Decline(AsPractitioner);

        Assert.Equal(CollaborationStatus.Declined, collab.Status);
    }

    [Fact]
    public void Withdraw_TransitionsToWithdrawn()
    {
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId, AsStudio);

        collab.Withdraw(AsStudio);

        Assert.Equal(CollaborationStatus.Withdrawn, collab.Status);
    }

    [Fact]
    public void Pause_ActiveCollaboration_TransitionsToPaused()
    {
        var collab = CreateActiveCollaboration();

        collab.Pause(AsPractitioner);

        Assert.Equal(CollaborationStatus.Paused, collab.Status);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    // #9801 — the dates the sheet's caption reads.
    [Fact]
    public void Accept_RecordsTheMomentItBecameActive_AndNoPause()
    {
        var clock = new FixedClock(new DateTimeOffset(2026, 5, 12, 9, 0, 0, TimeSpan.Zero));
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId, AsStudio);

        Assert.Null(collab.ActivatedAt);
        collab.Accept(AsPractitioner, clock);

        Assert.Equal(clock.Now, collab.ActivatedAt);
        Assert.Null(collab.PausedAt);
    }

    [Fact]
    public void Pause_RecordsWhenItWasPaused_AndKeepsTheActivationDay()
    {
        var clock = new FixedClock(new DateTimeOffset(2026, 5, 12, 9, 0, 0, TimeSpan.Zero));
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId, AsStudio);
        collab.Accept(AsPractitioner, clock);

        clock.Now = new DateTimeOffset(2026, 10, 20, 14, 30, 0, TimeSpan.Zero);
        collab.Pause(AsStudio, clock);

        Assert.Equal(clock.Now, collab.PausedAt);
        Assert.Equal(new DateTimeOffset(2026, 5, 12, 9, 0, 0, TimeSpan.Zero), collab.ActivatedAt);
    }

    [Fact]
    public void Resume_ClearsThePauseDate_AndKeepsTheActivationDay()
    {
        var clock = new FixedClock(new DateTimeOffset(2026, 5, 12, 9, 0, 0, TimeSpan.Zero));
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId, AsStudio);
        collab.Accept(AsPractitioner, clock);
        clock.Now = clock.Now.AddDays(10);
        collab.Pause(AsStudio, clock);

        clock.Now = clock.Now.AddDays(3);
        collab.Resume(AsStudio);

        Assert.Null(collab.PausedAt);
        Assert.Equal(new DateTimeOffset(2026, 5, 12, 9, 0, 0, TimeSpan.Zero), collab.ActivatedAt);
    }

    [Fact]
    public void End_ClearsThePauseDate()
    {
        var collab = CreateActiveCollaboration();
        collab.Pause(AsPractitioner);

        collab.End("test", AsPractitioner);

        Assert.Null(collab.PausedAt);
    }

    [Fact]
    public void Pause_WhenNotActive_Throws()
    {
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId, AsStudio);

        var ex = Assert.Throws<InvalidOperationException>(() => collab.Pause(AsPractitioner));

        Assert.Equal("studio_collaboration.not_active", ex.Message);
    }

    [Fact]
    public void Resume_PausedCollaboration_TransitionsToActive()
    {
        var collab = CreateActiveCollaboration();
        collab.Pause(AsPractitioner);

        collab.Resume(AsPractitioner);

        Assert.Equal(CollaborationStatus.Active, collab.Status);
    }

    [Fact]
    public void Resume_WhenNotPaused_Throws()
    {
        var collab = CreateActiveCollaboration();

        var ex = Assert.Throws<InvalidOperationException>(() => collab.Resume(AsPractitioner));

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

        collab.GrantPoruka(isEmergingTalent: true, AsStudio);

        Assert.True(collab.PorukaGranted);
    }

    [Fact]
    public void GrantPoruka_EmitsPorukaGrantedEvent()
    {
        var collab = CreateActiveCollaboration();

        collab.GrantPoruka(isEmergingTalent: true, AsStudio);

        var evt = Assert.Single(collab.DomainEvents.OfType<DomainEvents.PorukaGranted>());
        Assert.True(evt.IsEmergingTalent);
    }

    [Fact]
    public void GrantPoruka_WhenNotActive_Throws()
    {
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId, AsStudio);

        var ex = Assert.Throws<InvalidOperationException>(() => collab.GrantPoruka(false, AsStudio));

        Assert.Equal("studio_collaboration.not_active", ex.Message);
    }

    [Fact]
    public void GrantPoruka_Twice_Throws()
    {
        var collab = CreateActiveCollaboration();
        collab.GrantPoruka(false, AsStudio);

        var ex = Assert.Throws<InvalidOperationException>(() => collab.GrantPoruka(false, AsStudio));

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

    // ── #5544 / DEC-129: an invitation is answered by the side it was addressed to ──────────────────
    // The five transitions below took only the collaboration id until this change, so any signed-in
    // identity that could name one could take them. Each test names the WRONG party for its transition
    // and asserts the refusal, because "a party" was never the whole rule: which party is.

    private static StudioCollaboration InvitedByPractitioner() =>
        StudioCollaboration.Invite(Tenant, Actor, ProfileId, AsPractitioner);

    [Fact]
    public void Invite_RecordsWhichSideAskedFirst()
    {
        Assert.Equal(CollaborationPartyRole.Studio, StudioCollaboration.Invite(Tenant, Actor, ProfileId, AsStudio).InitiatedBy);
        Assert.Equal(CollaborationPartyRole.Practitioner, InvitedByPractitioner().InitiatedBy);
    }

    // A caller who holds neither identity cannot open a collaboration between two other parties either —
    // Invite asked nobody who they were before #5544.
    [Fact]
    public void Invite_ByAStranger_Throws()
    {
        var stranger = CollaborationParty.Practitioner(PlatformActorId.New());

        var ex = Assert.Throws<InvalidOperationException>(
            () => StudioCollaboration.Invite(Tenant, Actor, ProfileId, stranger));

        Assert.Equal("studio_collaboration.not_a_party", ex.Message);
    }

    // #5744 — one person can legitimately be both a practitioner and a studio's Host (AsStudio/
    // AsPractitioner cover that split identity elsewhere in this file), but never both of THIS SAME
    // collaboration: that combination means the studio and the practitioner it would invite are the
    // same real person, asking themselves for space.
    [Fact]
    public void Invite_ByAPractitionerAskingTheirOwnStudio_Throws()
    {
        var ownStudio = CollaborationParty.Caller(Actor, Tenant);

        var ex = Assert.Throws<InvalidOperationException>(
            () => StudioCollaboration.Invite(Tenant, Actor, ProfileId, ownStudio));

        Assert.Equal("studio_collaboration.cannot_be_own_studio", ex.Message);
    }

    // The other direction of the same identity: a Host inviting their own practitioner actor onto their
    // own studio's roster resolves to the identical (Tenant, Actor) pair, so it is refused for the same
    // reason — the guard reads both identities off the caller, not off which page called Invite.
    [Fact]
    public void Invite_ByAHostAddingTheirOwnPractitionerActor_Throws()
    {
        var ownStudio = CollaborationParty.Caller(Actor, Tenant);

        var ex = Assert.Throws<InvalidOperationException>(
            () => StudioCollaboration.Invite(Tenant, Actor, ProfileId, ownStudio, targetStudioInstructorId: Guid.NewGuid()));

        Assert.Equal("studio_collaboration.cannot_be_own_studio", ex.Message);
    }

    // A practitioner who also hosts a DIFFERENT studio is not caught by the guard — only the exact
    // (Tenant, Actor) pair this collaboration would carry triggers it.
    [Fact]
    public void Invite_ByAPractitionerAskingADifferentStudioTheyAlsoHost_Succeeds()
    {
        var otherTenant = new TenantId(Guid.NewGuid());
        var hostOfOtherStudio = CollaborationParty.Caller(Actor, otherTenant);

        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId, hostOfOtherStudio);

        Assert.Equal(CollaborationStatus.Invited, collab.Status);
    }

    [Fact]
    public void Accept_ByTheSideThatSentTheInvitation_Throws()
    {
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId, AsStudio);

        var ex = Assert.Throws<InvalidOperationException>(() => collab.Accept(AsStudio));

        Assert.Equal("studio_collaboration.not_the_addressee", ex.Message);
        Assert.Equal(CollaborationStatus.Invited, collab.Status);
    }

    // The mirror case, and the one the old code could not express at all: when the PRACTITIONER asked for
    // space (#4785), the studio is the addressee and the practitioner may not accept on its behalf.
    [Fact]
    public void Accept_OfAPractitionersOwnRequest_IsTheStudiosToTake()
    {
        var collab = InvitedByPractitioner();

        Assert.Throws<InvalidOperationException>(() => collab.Accept(AsPractitioner));

        collab.Accept(AsStudio);
        Assert.Equal(CollaborationStatus.Active, collab.Status);
    }

    [Fact]
    public void Decline_ByTheSideThatSentTheInvitation_Throws()
    {
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId, AsStudio);

        var ex = Assert.Throws<InvalidOperationException>(() => collab.Decline(AsStudio));

        Assert.Equal("studio_collaboration.not_the_addressee", ex.Message);
    }

    // DECLINING AND WITHDRAWING ARE NOT THE SAME ACT: one refuses an offer, the other takes it back. The
    // practitioner's own page offered Withdraw on every Invited row until #5544, including invitations
    // the studio had sent — which the blueprint attributes to the studio.
    [Fact]
    public void Withdraw_ByTheSideTheInvitationWasSentTo_Throws()
    {
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId, AsStudio);

        var ex = Assert.Throws<InvalidOperationException>(() => collab.Withdraw(AsPractitioner));

        Assert.Equal("studio_collaboration.not_the_initiator", ex.Message);
        Assert.Equal(CollaborationStatus.Invited, collab.Status);
    }

    [Fact]
    public void Withdraw_OfAPractitionersOwnRequest_IsThePractitionersToTake()
    {
        var collab = InvitedByPractitioner();

        Assert.Throws<InvalidOperationException>(() => collab.Withdraw(AsStudio));

        collab.Withdraw(AsPractitioner);
        Assert.Equal(CollaborationStatus.Withdrawn, collab.Status);
    }

    // A row invited before InitiatedBy existed records Unknown, and nothing can reconstruct the direction
    // after the fact. Such a row keeps the PRE-#5544 rule for these three — either party, having first
    // proved it is a party — rather than stranding two real people mid-invitation over an attribution
    // nobody is owed. The hole this issue closes is the STRANGER, and that stays closed for them too.
    [Fact]
    public void ARowInvitedBeforeTheInitiatorWasRecorded_LetsEitherPartyAnswer_ButStillRefusesAStranger()
    {
        var legacy = LegacyInvitedCollaboration();
        Assert.Equal(CollaborationPartyRole.Unknown, legacy.InitiatedBy);

        var stranger = CollaborationParty.Practitioner(PlatformActorId.New());
        Assert.Equal(
            "studio_collaboration.not_a_party",
            Assert.Throws<InvalidOperationException>(() => legacy.Accept(stranger)).Message);

        LegacyInvitedCollaboration().Withdraw(AsPractitioner);
        LegacyInvitedCollaboration().Withdraw(AsStudio);
        LegacyInvitedCollaboration().Decline(AsStudio);
        legacy.Accept(AsStudio);

        Assert.Equal(CollaborationStatus.Active, legacy.Status);
    }

    // EF materializes a pre-#5544 row through the private parameterless constructor, leaving InitiatedBy
    // at the enum's default — the same 0 the migration writes into every existing row. Reproduced here
    // without a database, because the fallback above is only reachable through that shape.
    private static StudioCollaboration LegacyInvitedCollaboration()
    {
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId, AsStudio);
        typeof(StudioCollaboration)
            .GetProperty(nameof(StudioCollaboration.InitiatedBy))!
            .SetValue(collab, CollaborationPartyRole.Unknown);
        return collab;
    }

    // A stale tab is the common way to hit these, and it must be told what actually happened. The
    // party check that runs first is only «are you a party at all»; the status is checked before the
    // addressee/initiator refinement, so an invitation somebody already answered reports not_invited
    // rather than telling its own sender it was never addressed to them.
    [Fact]
    public void Accept_OnAnAlreadyAnsweredInvitation_ReportsTheStatus_NotTheParty()
    {
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId, AsStudio);
        collab.Accept(AsPractitioner);

        var ex = Assert.Throws<InvalidOperationException>(() => collab.Accept(AsStudio));

        Assert.Equal("studio_collaboration.not_invited", ex.Message);
    }

    [Fact]
    public void Withdraw_OnAnAlreadyAnsweredInvitation_ReportsTheStatus_NotTheParty()
    {
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId, AsStudio);
        collab.Decline(AsPractitioner);

        var ex = Assert.Throws<InvalidOperationException>(() => collab.Withdraw(AsPractitioner));

        Assert.Equal("studio_collaboration.not_invited", ex.Message);
    }

    // ...but a STRANGER still learns nothing about a collaboration they are not in, whatever its
    // status. That is why «are you a party» stays first and is not folded into the refinement.
    [Fact]
    public void Accept_ByAStranger_StillReportsNotAParty_EvenWhenTheStatusIsAlsoWrong()
    {
        var collab = CreateActiveCollaboration();
        var stranger = CollaborationParty.Practitioner(PlatformActorId.New());

        var ex = Assert.Throws<InvalidOperationException>(() => collab.Accept(stranger));

        Assert.Equal("studio_collaboration.not_a_party", ex.Message);
    }

    // ── grant-poruka: the studio's own act, and the only irreversible one here ──────────────────────
    // It appends to an APPEND-ONLY TrustLedger (DEC-020), so an entry written by the wrong hand cannot be
    // deleted, only compensated. Until #5544 this route took the id alone — and the practitioner's page
    // offered the key, which meant the person being endorsed was the one staking the studio's Довіра.

    [Fact]
    public void GrantPoruka_ByThePractitionerBeingEndorsed_Throws()
    {
        var collab = CreateActiveCollaboration();

        var ex = Assert.Throws<InvalidOperationException>(() => collab.GrantPoruka(false, AsPractitioner));

        Assert.Equal("studio_collaboration.not_the_studio", ex.Message);
        Assert.False(collab.PorukaGranted);
        Assert.Empty(collab.DomainEvents.OfType<DomainEvents.PorukaGranted>());
    }

    [Fact]
    public void GrantPoruka_ByAStranger_Throws()
    {
        var collab = CreateActiveCollaboration();
        var stranger = CollaborationParty.Studio(new TenantId(Guid.NewGuid()));

        var ex = Assert.Throws<InvalidOperationException>(() => collab.GrantPoruka(false, stranger));

        Assert.Equal("studio_collaboration.not_a_party", ex.Message);
        Assert.False(collab.PorukaGranted);
    }

    // A person who is BOTH — a practitioner hosting their own studio — resolves as the practitioner, so
    // they cannot vouch for themselves. This falls out of ResolveParty's ordering rather than needing its
    // own rule, and it is the one case where that ordering is doing real work beyond attribution.
    [Fact]
    public void GrantPoruka_ByAPractitionerWhoAlsoHostsTheStudio_Throws()
    {
        var collab = CreateActiveCollaboration();

        var ex = Assert.Throws<InvalidOperationException>(
            () => collab.GrantPoruka(false, CollaborationParty.Caller(Actor, Tenant)));

        Assert.Equal("studio_collaboration.not_the_studio", ex.Message);
    }

    // ── pause: either party, deliberately ───────────────────────────────────────────────────────────

    [Fact]
    public void Pause_ByEitherParty_Succeeds()
    {
        CreateActiveCollaboration().Pause(AsPractitioner);
        CreateActiveCollaboration().Pause(AsStudio);
    }

    [Fact]
    public void Pause_ByAStranger_Throws()
    {
        var collab = CreateActiveCollaboration();
        var stranger = CollaborationParty.Practitioner(PlatformActorId.New());

        var ex = Assert.Throws<InvalidOperationException>(() => collab.Pause(stranger));

        Assert.Equal("studio_collaboration.not_a_party", ex.Message);
        Assert.Equal(CollaborationStatus.Active, collab.Status);
    }

    // ── resume: the side that paused, and nobody else (owner ruling 2026-09-10, DEC-129 point 3) ────
    // A pause the other party can lift on arrival is not a pause, and the side that needed the break
    // would be captive to the side that did not. The other side is not trapped by this: End is
    // unilateral for either party at any time, which is the escape a pause deliberately is not.

    [Fact]
    public void Resume_ByThePartyThatDidNotPause_Throws()
    {
        var collab = CreateActiveCollaboration();
        collab.Pause(AsPractitioner);

        var ex = Assert.Throws<InvalidOperationException>(() => collab.Resume(AsStudio));

        Assert.Equal("studio_collaboration.not_the_pausing_party", ex.Message);
        Assert.Equal(CollaborationStatus.Paused, collab.Status);
    }

    [Fact]
    public void Resume_ByTheStudioThatPaused_Succeeds_AndThePractitionerCannot()
    {
        var collab = CreateActiveCollaboration();
        collab.Pause(AsStudio);

        Assert.Throws<InvalidOperationException>(() => collab.Resume(AsPractitioner));

        collab.Resume(AsStudio);
        Assert.Equal(CollaborationStatus.Active, collab.Status);
    }

    // The escape hatch that makes the asymmetry acceptable: whoever cannot resume can still leave.
    [Fact]
    public void APauseTheOtherSideCannotLift_CanStillBeEndedByThem()
    {
        var collab = CreateActiveCollaboration();
        collab.Pause(AsStudio);

        collab.End("collaboration_end.by_mutual_agreement", AsPractitioner);

        Assert.Equal(CollaborationStatus.Ended, collab.Status);
    }

    // PausedBy must not outlive the pause it describes: after a resume the collaboration is Active and
    // either party may pause it again, so a stale value would silently hand the next pause to the wrong
    // side. Cleared on End for the same reason.
    [Fact]
    public void PausedBy_IsClearedWhenTheCollaborationLeavesPaused()
    {
        var collab = CreateActiveCollaboration();
        collab.Pause(AsStudio);
        Assert.Equal(CollaborationPartyRole.Studio, collab.PausedBy);

        collab.Resume(AsStudio);
        Assert.Equal(CollaborationPartyRole.Unknown, collab.PausedBy);

        collab.Pause(AsPractitioner);
        collab.Resume(AsPractitioner);
        Assert.Equal(CollaborationStatus.Active, collab.Status);
    }

    // A row paused before PausedBy existed carries Unknown and keeps the pre-#5544 rule — either party.
    // Same reasoning as a legacy invitation's direction: nothing can reconstruct who paused it, and a
    // guess would strand a live pause rather than close a hole. Being a party is still required.
    [Fact]
    public void ARowPausedBeforeThePauserWasRecorded_LetsEitherPartyResume_ButNotAStranger()
    {
        var collab = CreateActiveCollaboration();
        collab.Pause(AsStudio);
        typeof(StudioCollaboration)
            .GetProperty(nameof(StudioCollaboration.PausedBy))!
            .SetValue(collab, CollaborationPartyRole.Unknown);

        Assert.Equal(
            "studio_collaboration.not_a_party",
            Assert.Throws<InvalidOperationException>(
                () => collab.Resume(CollaborationParty.Practitioner(PlatformActorId.New()))).Message);

        collab.Resume(AsPractitioner);
        Assert.Equal(CollaborationStatus.Active, collab.Status);
    }

    [Fact]
    public void Resume_ByAStranger_Throws()
    {
        var collab = CreateActiveCollaboration();
        collab.Pause(AsPractitioner);
        var stranger = CollaborationParty.Practitioner(PlatformActorId.New());

        var ex = Assert.Throws<InvalidOperationException>(() => collab.Resume(stranger));

        Assert.Equal("studio_collaboration.not_a_party", ex.Message);
        Assert.Equal(CollaborationStatus.Paused, collab.Status);
    }

    private static readonly CollaborationParty AsPractitioner = CollaborationParty.Practitioner(Actor);
    private static readonly CollaborationParty AsStudio = CollaborationParty.Studio(Tenant);

    // #5544 — every fixture below invites STUDIO→practitioner, so the practitioner is the invitation's
    // ADDRESSEE (Accept/Decline) and the studio its INITIATOR (Withdraw). The tests that matter for the
    // ruling build the other direction explicitly, because that is the case the old code could not tell
    // apart from this one.

    private static StudioCollaboration CreateActiveCollaboration()
    {
        var collab = StudioCollaboration.Invite(Tenant, Actor, ProfileId, AsStudio);
        collab.Accept(AsPractitioner);
        return collab;
    }
}
