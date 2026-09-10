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
        Guid? targetStudioInstructorId)
    {
        Id = id;
        TenantId = tenantId;
        PractitionerActorId = practitionerActorId;
        ProfileId = profileId;
        Status = CollaborationStatus.Invited;
        TargetStudioInstructorId = targetStudioInstructorId;
    }

    public static StudioCollaboration Invite(
        TenantId tenantId,
        PlatformActorId practitionerActorId,
        PractitionerProfileId profileId,
        Guid? targetStudioInstructorId = null)
    {
        var collaboration = new StudioCollaboration(
            CollaborationId.New(), tenantId, practitionerActorId, profileId, targetStudioInstructorId);

        collaboration.AddDomainEvent(new CollaborationInvited(
            collaboration.Id, tenantId, practitionerActorId, profileId, DateTimeOffset.UtcNow));

        return collaboration;
    }

    public void Accept()
    {
        if (Status != CollaborationStatus.Invited)
            throw new InvalidOperationException("studio_collaboration.not_invited");

        Status = CollaborationStatus.Active;
        AddDomainEvent(new CollaborationActivated(
            Id, TenantId, PractitionerActorId, TargetStudioInstructorId, DateTimeOffset.UtcNow));
    }

    public void Decline()
    {
        if (Status != CollaborationStatus.Invited)
            throw new InvalidOperationException("studio_collaboration.not_invited");

        Status = CollaborationStatus.Declined;
    }

    public void Withdraw()
    {
        if (Status != CollaborationStatus.Invited)
            throw new InvalidOperationException("studio_collaboration.not_invited");

        Status = CollaborationStatus.Withdrawn;
    }

    public void Pause()
    {
        if (Status != CollaborationStatus.Active)
            throw new InvalidOperationException("studio_collaboration.not_active");

        Status = CollaborationStatus.Paused;
    }

    public void Resume()
    {
        if (Status != CollaborationStatus.Paused)
            throw new InvalidOperationException("studio_collaboration.not_paused");

        Status = CollaborationStatus.Active;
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
        AddDomainEvent(new CollaborationEnded(Id, TenantId, PractitionerActorId, reasonCode, role, DateTimeOffset.UtcNow));
    }

    // Practitioner is tested first so a person who is BOTH (a practitioner hosting their own studio) ends
    // as the practitioner — the identity the collaboration is about.
    private CollaborationPartyRole ResolveParty(CollaborationParty party) => party switch
    {
        { ActorId: { } actorId } when actorId == PractitionerActorId => CollaborationPartyRole.Practitioner,
        { TenantId: { } tenantId } when tenantId == TenantId => CollaborationPartyRole.Studio,
        _ => throw new InvalidOperationException("studio_collaboration.not_a_party")
    };

    public void GrantPoruka(bool isEmergingTalent)
    {
        if (Status != CollaborationStatus.Active)
            throw new InvalidOperationException("studio_collaboration.not_active");

        if (PorukaGranted)
            throw new InvalidOperationException("studio_collaboration.poruka_already_granted");

        PorukaGranted = true;
        AddDomainEvent(new Domain.Events.PorukaGranted(Id, TenantId, PractitionerActorId, isEmergingTalent, DateTimeOffset.UtcNow));
    }

    private void AddDomainEvent(object domainEvent) => _domainEvents.Add(domainEvent);
}
