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

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();


    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core for materialization.
    private StudioCollaboration() { }

    private StudioCollaboration(
        CollaborationId id,
        TenantId tenantId,
        PlatformActorId practitionerActorId,
        PractitionerProfileId profileId)
    {
        Id = id;
        TenantId = tenantId;
        PractitionerActorId = practitionerActorId;
        ProfileId = profileId;
        Status = CollaborationStatus.Invited;
    }

    public static StudioCollaboration Invite(
        TenantId tenantId,
        PlatformActorId practitionerActorId,
        PractitionerProfileId profileId)
    {
        var collaboration = new StudioCollaboration(
            CollaborationId.New(), tenantId, practitionerActorId, profileId);

        collaboration.AddDomainEvent(new CollaborationInvited(
            collaboration.Id, tenantId, practitionerActorId, profileId, DateTimeOffset.UtcNow));

        return collaboration;
    }

    public void Accept()
    {
        if (Status != CollaborationStatus.Invited)
            throw new InvalidOperationException("studio_collaboration.not_invited");

        Status = CollaborationStatus.Active;
        AddDomainEvent(new CollaborationActivated(Id, TenantId, PractitionerActorId, DateTimeOffset.UtcNow));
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

    public void End(string reasonCode)
    {
        if (string.IsNullOrWhiteSpace(reasonCode))
            throw new InvalidOperationException("studio_collaboration.reason_code_required");

        if (Status is CollaborationStatus.Declined
            or CollaborationStatus.Withdrawn
            or CollaborationStatus.Ended)
            throw new InvalidOperationException("studio_collaboration.already_terminal");

        Status = CollaborationStatus.Ended;
        AddDomainEvent(new CollaborationEnded(Id, TenantId, PractitionerActorId, reasonCode, DateTimeOffset.UtcNow));
    }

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
