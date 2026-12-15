// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Domain.Events;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Practitioner.Domain.Collaborations;

public sealed class StudioCollaboration : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public CollaborationId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public PlatformActorId PractitionerActorId { get; private set; }
    public PractitionerProfileId ProfileId { get; private set; }
    public CollaborationStatus Status { get; private set; }
    public bool PorukaGranted { get; private set; }
    // #5544 — WHICH SIDE ASKED. An invitation used to travel one way only, and the blueprint's state
    // machine still annotates Accept/Decline «(practitioner)» and Withdraw «(studio)» from that era. Since
    // #4785 a practitioner can ask a studio for space through the same InviteCollaborationHandler, so the
    // status alone no longer says whose move Invited is: the answer is the initiator's, and it has to be
    // recorded at invite time because nothing later can reconstruct it. Unknown = a row invited before this
    // field existed; see the transitions for what that does and does not gate.
    public CollaborationPartyRole InitiatedBy { get; private set; }
    // #5544 — WHO PAUSED IT, for as long as it is paused. Resume belongs to that side alone (owner
    // ruling, DEC-129 point 3): a pause the other party can lift the moment it lands is not a pause,
    // and the side that needed the break would be captive to the side that did not. Cleared when the
    // collaboration leaves Paused, so it never outlives the pause it describes. Unknown = paused before
    // this field existed, or not paused at all.
    public CollaborationPartyRole PausedBy { get; private set; }
    // #5609 — WHEN it was sent, for the sender's own "sent Sep 14" line: the aggregate is the only
    // place that knows, and CollaborationInvited's OccurredAt is an event payload, not a queryable
    // fact once the outbox has drained it. Existing rows predate this field; the migration backfills
    // them to the migration's own run time (an approximation, same honesty gap InitiatedBy/PausedBy
    // already carry for their own pre-field rows) — acceptable here because Invited is short-lived
    // (StudioCollaboration.RequireInitiator's own comment), so the gap drains on its own.
    public DateTimeOffset InvitedAt { get; private set; }
    // #9801 — WHEN it became Active (the answer to the invitation), for the sheet's «співпраця активна · з 12 травня».
    // Set once, by Accept; a pause and a resume do not move it. Null = a row that became Active before this field existed:
    // nothing can reconstruct the day, so the sheet then shows the caption without one.
    public DateTimeOffset? ActivatedAt { get; private set; }
    // #9801 — WHEN it was last paused, for as long as it is paused, for the sheet's «співпрацю призупинив простір · 20 жовтня».
    // Cleared with PausedBy when the collaboration leaves Paused. Null = not paused, or paused before this field existed.
    public DateTimeOffset? PausedAt { get; private set; }
    // #4456 — opaque, host-designated at invite time: "this invite is for that existing StudioInstructor
    // placeholder row". Practitioner cannot reference Scheduling's StudioInstructorId, so this is a raw
    // Guid the aggregate never interprets — it only carries it from Invite through to CollaborationActivated
    // for the Web-layer composition root to resolve. Null = no placeholder designated (today's behaviour).
    public Guid? TargetStudioInstructorId { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();


    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core for materialization.
    private StudioCollaboration() { }

    private StudioCollaboration(
        CollaborationId id,
        TenantId tenantId,
        PlatformActorId practitionerActorId,
        PractitionerProfileId profileId,
        CollaborationPartyRole initiatedBy,
        Guid? targetStudioInstructorId,
        DateTimeOffset invitedAt)
    {
        Id = id;
        TenantId = tenantId;
        PractitionerActorId = practitionerActorId;
        ProfileId = profileId;
        Status = CollaborationStatus.Invited;
        InitiatedBy = initiatedBy;
        TargetStudioInstructorId = targetStudioInstructorId;
        InvitedAt = invitedAt;
    }

    // The inviter hands over their OWN identities and this decides which side that makes them, the same
    // way every other transition does — a caller cannot declare "I am the studio". Two callers reach here:
    // a host inviting a practitioner onto their roster, and (since #4785) a practitioner asking a studio
    // for space. Someone who is neither is refused outright: before #5544 this method asked nobody who
    // they were, so a signed-in identity could invite any practitioner into any studio.
    public static StudioCollaboration Invite(
        TenantId tenantId,
        PlatformActorId practitionerActorId,
        PractitionerProfileId profileId,
        CollaborationParty invitedBy,
        Guid? targetStudioInstructorId = null)
    {
        // #5744 — the inviter holds BOTH identities this row would carry: their own practitioner actor
        // id, and Host of the target studio. That combination is only producible by one real person (a
        // forged claim resolves to no party, per ResolveParty below), so it means the studio and the
        // practitioner are the same person — a collaboration with oneself, not between two parties.
        if (invitedBy.ActorId == practitionerActorId && invitedBy.TenantId == tenantId)
            throw new InvalidOperationException("studio_collaboration.cannot_be_own_studio");

        var initiatedBy = ResolveParty(invitedBy, tenantId, practitionerActorId);
        var invitedAt = DateTimeOffset.UtcNow;

        var collaboration = new StudioCollaboration(
            CollaborationId.New(), tenantId, practitionerActorId, profileId, initiatedBy, targetStudioInstructorId, invitedAt);

        collaboration.AddDomainEvent(new CollaborationInvited(
            collaboration.Id, tenantId, practitionerActorId, profileId, invitedAt));

        return collaboration;
    }

    // AN INVITATION IS ANSWERED BY THE SIDE IT WAS ADDRESSED TO — DEC-129, #5544. Which side that is
    // follows from InitiatedBy, not from the status and not from which page rendered the button: the
    // studio answers a practitioner's request for space, and the practitioner answers a studio's invite.
    public void Accept(CollaborationParty acceptedBy, TimeProvider? clock = null)
    {
        // ORDER MATTERS, and it is three steps rather than two. Being a party at all is checked first
        // (a stranger learns nothing about a collaboration they are not in), the STATUS second, and
        // only then which party this transition belongs to. Putting the addressee check first told the
        // studio «this invitation was not addressed to you» when its own stale tab re-sent an accept
        // for an invitation the practitioner had already answered — true of the transition, and a
        // misleading account of what actually happened.
        ResolveParty(acceptedBy);

        if (Status != CollaborationStatus.Invited)
            throw new InvalidOperationException("studio_collaboration.not_invited");

        RequireAddressee(acceptedBy);

        var now = (clock ?? TimeProvider.System).GetUtcNow();
        Status = CollaborationStatus.Active;
        ActivatedAt = now;
        AddDomainEvent(new CollaborationActivated(
            Id, TenantId, PractitionerActorId, TargetStudioInstructorId, now));
    }

    public void Decline(CollaborationParty declinedBy)
    {
        ResolveParty(declinedBy);

        if (Status != CollaborationStatus.Invited)
            throw new InvalidOperationException("studio_collaboration.not_invited");

        RequireAddressee(declinedBy);

        Status = CollaborationStatus.Declined;
    }

    // ...AND WITHDRAWN BY THE SIDE THAT SENT IT. Declining and withdrawing are not the same act wearing
    // two names: one refuses an offer, the other takes it back, and the pair of them is why this needs
    // the initiator recorded rather than a rule about who is a practitioner.
    public void Withdraw(CollaborationParty withdrawnBy)
    {
        ResolveParty(withdrawnBy);

        if (Status != CollaborationStatus.Invited)
            throw new InvalidOperationException("studio_collaboration.not_invited");

        RequireInitiator(withdrawnBy);

        Status = CollaborationStatus.Withdrawn;
    }

    // EITHER PARTY, as the blueprint's state machine has always said. Pausing is unilateral and needs no
    // agreement — a party who cannot stop without the other's consent is captive, which is the same
    // reasoning DEC-128 applied to ending.
    public void Pause(CollaborationParty pausedBy, TimeProvider? clock = null)
    {
        var role = ResolveParty(pausedBy);

        if (Status != CollaborationStatus.Active)
            throw new InvalidOperationException("studio_collaboration.not_active");

        Status = CollaborationStatus.Paused;
        PausedBy = role;
        PausedAt = (clock ?? TimeProvider.System).GetUtcNow();
    }

    // ...AND RESUMED BY THE SIDE THAT PAUSED IT, and nobody else. The other side is not trapped by
    // that: End is unilateral for either party at any time (DEC-128), which is the escape a pause
    // deliberately is not. So the asymmetry costs nobody their freedom to leave — only the freedom to
    // overrule someone else's need for a break, which is not a freedom this platform grants.
    public void Resume(CollaborationParty resumedBy)
    {
        var role = ResolveParty(resumedBy);

        if (Status != CollaborationStatus.Paused)
            throw new InvalidOperationException("studio_collaboration.not_paused");

        // Unknown = paused before PausedBy existed; the pre-#5544 rule stands for that row, exactly as
        // it does for a legacy invitation's direction. Nothing can reconstruct who paused it.
        if (PausedBy != CollaborationPartyRole.Unknown && role != PausedBy)
            throw new InvalidOperationException("studio_collaboration.not_the_pausing_party");

        Status = CollaborationStatus.Active;
        PausedBy = CollaborationPartyRole.Unknown;
        PausedAt = null;
    }

    // EITHER PARTY may end an active or paused collaboration — practitioner-first-blueprint.md §4's state
    // machine has said so since it was written ("Active --> Ended : EndCollaboration (either party)"), but
    // until #5505 only the practitioner had a caller, and `End` asked nobody who they were: the id was the
    // whole authorization, so any signed-in identity that could name a collaboration could end it. The
    // party check lives HERE rather than in the endpoint because it is decided by this aggregate's own
    // TenantId/PractitionerActorId — an authorization rule the application layer cannot answer without
    // reading the aggregate anyway, and one that must hold for every caller, not only the HTTP one.
    public void End(string reasonCode, CollaborationParty endedBy)
    {
        var role = ResolveParty(endedBy);

        if (string.IsNullOrWhiteSpace(reasonCode))
            throw new InvalidOperationException("studio_collaboration.reason_code_required");

        if (Status is CollaborationStatus.Declined
            or CollaborationStatus.Withdrawn
            or CollaborationStatus.Ended)
            throw new InvalidOperationException("studio_collaboration.already_terminal");

        Status = CollaborationStatus.Ended;
        PausedBy = CollaborationPartyRole.Unknown;
        PausedAt = null;
        AddDomainEvent(new CollaborationEnded(Id, TenantId, PractitionerActorId, reasonCode, role, DateTimeOffset.UtcNow));
    }

    /// <summary>Refuses a caller who is neither the practitioner nor the studio (<c>studio_collaboration.not_a_party</c>) — for a reader outside the aggregate that must
    /// not act, or answer anything about the collaboration, before the transition's own party check (#7438).</summary>
    public void RequireParty(CollaborationParty party) => ResolveParty(party);

    // Practitioner is tested first so a person who is BOTH (a practitioner hosting their own studio) acts
    // as the practitioner — the identity the collaboration is about.
    private CollaborationPartyRole ResolveParty(CollaborationParty party)
        => ResolveParty(party, TenantId, PractitionerActorId);

    // Static so Invite can use the same rule before an instance exists.
    private static CollaborationPartyRole ResolveParty(
        CollaborationParty party, TenantId tenantId, PlatformActorId practitionerActorId) => party switch
        {
            { ActorId: { } actorId } when actorId == practitionerActorId => CollaborationPartyRole.Practitioner,
            { TenantId: { } claimed } when claimed == tenantId => CollaborationPartyRole.Studio,
            _ => throw new InvalidOperationException("studio_collaboration.not_a_party")
        };

    private void RequireAddressee(CollaborationParty party)
    {
        var role = ResolveParty(party);
        if (InitiatedBy == CollaborationPartyRole.Unknown || role != InitiatedBy) return;
        throw new InvalidOperationException("studio_collaboration.not_the_addressee");
    }

    private void RequireInitiator(CollaborationParty party)
    {
        var role = ResolveParty(party);
        if (InitiatedBy == CollaborationPartyRole.Unknown || role == InitiatedBy) return;
        throw new InvalidOperationException("studio_collaboration.not_the_initiator");
    }

    // A ROW INVITED BEFORE #5544 RECORDED NO INITIATOR, and nothing can reconstruct one after the fact:
    // both directions of invite were already live (#4785) and left byte-identical rows. Such a row falls
    // back to the pre-#5544 rule for these three transitions — EITHER PARTY, having first proved it is a
    // party at all, which is the hole this issue actually closes. Backfilling a guess instead ("they must
    // all be studio-invited") would hand the wrong side of some real collaboration the right to withdraw
    // an invitation it never sent — the same hole, re-opened by a migration and harder to see. Refusing
    // both sides was the other candidate and is worse still: it strands live invitations that two real
    // people are in the middle of answering, to buy an attribution nobody is owed. Invited is short-lived,
    // so this fallback drains on its own.

    // THE STUDIO'S ACT AND NOBODY ELSE'S. Порука is an endorsement the studio stakes its own Довіра on
    // (DEC-020), and GrantPorukaHandler appends it to an append-only TrustLedger naming both parties —
    // `trust_ledger_entries` carries an append-only trigger, so an entry written by a stranger who guessed
    // a collaboration id cannot be deleted, only compensated. Every other transition on this aggregate
    // moves a status that can be moved back; this one cannot, which is why its guard is not
    // interchangeable with theirs even though the code looks the same.
    public void GrantPoruka(bool isEmergingTalent, CollaborationParty grantedBy)
    {
        if (ResolveParty(grantedBy) != CollaborationPartyRole.Studio)
            throw new InvalidOperationException("studio_collaboration.not_the_studio");

        if (Status != CollaborationStatus.Active)
            throw new InvalidOperationException("studio_collaboration.not_active");

        if (PorukaGranted)
            throw new InvalidOperationException("studio_collaboration.poruka_already_granted");

        PorukaGranted = true;
        AddDomainEvent(new Domain.Events.PorukaGranted(Id, TenantId, PractitionerActorId, isEmergingTalent, DateTimeOffset.UtcNow));
    }

    private void AddDomainEvent(object domainEvent) => _domainEvents.Add(domainEvent);
}
