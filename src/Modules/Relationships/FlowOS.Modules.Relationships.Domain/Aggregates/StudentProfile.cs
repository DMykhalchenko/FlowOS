// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Relationships.Domain.Aggregates;

public sealed class StudentProfile : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public StudentProfileId Id { get; private set; }
    public PlatformActorId ActorId { get; private set; }
    public string DisplayName { get; private set; } = null!;
    public StudentStatus Status { get; private set; }
    public IReadOnlyList<string> DisciplinePreferences { get; private set; } = [];
    public Location? Location { get; private set; }

    // Source for derived practice-time ("практикує N років") on the hero — set once at creation.
    public DateTimeOffset CreatedAtUtc { get; private set; }

    public bool OnboardingSkipped { get; private set; }
    public bool IsOnboardingComplete => DisciplinePreferences.Count > 0;
    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core for materialization.
    private StudentProfile() { }

    private StudentProfile(StudentProfileId id, PlatformActorId actorId, string displayName)
    {
        Id = id;
        ActorId = actorId;
        DisplayName = displayName;
        Status = StudentStatus.Active;
    }

    public static StudentProfile Provision(PlatformActorId actorId, string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
            throw new InvalidOperationException("student.display_name_required");

        var profile = new StudentProfile(StudentProfileId.New(), actorId, displayName);
        profile.CreatedAtUtc = DateTimeOffset.UtcNow;
        profile.AddDomainEvent(new StudentProfileProvisioned(actorId, profile.Id, displayName, DateTimeOffset.UtcNow));
        return profile;
    }

    // #3887 — mirrors PractitionerProfile.SetDisplayName: the name was set once at Provision and never
    // editable again.
    public void SetDisplayName(string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
            throw new InvalidOperationException("student.display_name_required");

        DisplayName = displayName.Trim();
        AddDomainEvent(new StudentDisplayNameSet(ActorId, Id, DisplayName, DateTimeOffset.UtcNow));
    }

    public void SetDisciplinePreferences(IReadOnlyList<string> disciplines)
    {
        if (disciplines.Count == 0)
            throw new InvalidOperationException("student.at_least_one_discipline_required");

        DisciplinePreferences = [.. disciplines];
        OnboardingSkipped = false;
        AddDomainEvent(new StudentDisciplinePreferencesSet(ActorId, Id, DisciplinePreferences, DateTimeOffset.UtcNow));
    }

    public void SetLocation(Location location)
    {
        Location = location;
        AddDomainEvent(new StudentLocationSet(ActorId, Id, location.City, DateTimeOffset.UtcNow));
    }

    public void Suspend(string reasonCode)
    {
        if (string.IsNullOrWhiteSpace(reasonCode))
            throw new InvalidOperationException("student.reason_code_required");

        if (Status != StudentStatus.Active)
            throw new InvalidOperationException("student.profile_not_active");

        Status = StudentStatus.Suspended;
    }

    public void Reinstate()
    {
        if (Status != StudentStatus.Suspended)
            throw new InvalidOperationException("student.profile_not_suspended");

        Status = StudentStatus.Active;
    }

    private void AddDomainEvent(object domainEvent) => _domainEvents.Add(domainEvent);
}
