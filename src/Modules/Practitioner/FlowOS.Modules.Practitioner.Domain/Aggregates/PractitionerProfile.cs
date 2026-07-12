using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Events;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Practitioner.Domain.Aggregates;

public sealed class PractitionerProfile : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];
    private readonly List<PractitionerDiscipline> _disciplines = [];
    private readonly List<MediaRef> _gallery = [];

    private const int MaxGalleryItems = 12;

    public PractitionerProfileId Id { get; private set; }
    public PlatformActorId ActorId { get; private set; }
    public string DisplayName { get; private set; } = null!;
    public PractitionerSlug Slug { get; private set; }
    public PractitionerStatus Status { get; private set; }

    // Optional avatar, held inline as an opaque MediaRef (ADR-0011) keyed under the platform
    // actor's scope (DEC-032 — ownership mirrors the owner). Never a URL.
    public MediaRef? Avatar { get; private set; }

    // Optional self-declared practice city, surfaced on the unified Profile hero (#1753).
    public Location? Location { get; private set; }

    // Source for derived practice-time ("практикує N років") on the hero — set once at creation.
    public DateTimeOffset CreatedAtUtc { get; private set; }

    public IReadOnlyCollection<PractitionerDiscipline> Disciplines => _disciplines.AsReadOnly();
    public IReadOnlyCollection<MediaRef> Gallery => _gallery.AsReadOnly();
    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core for materialization.
    private PractitionerProfile() { }

    private PractitionerProfile(PractitionerProfileId id, PlatformActorId actorId, string displayName, PractitionerSlug slug)
    {
        Id = id;
        ActorId = actorId;
        DisplayName = displayName;
        Slug = slug;
        Status = PractitionerStatus.Draft;
    }

    public static PractitionerProfile Create(PlatformActorId actorId, string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
            throw new InvalidOperationException("practitioner.display_name_required");

        var slug = PractitionerSlug.Derive(displayName);
        var profile = new PractitionerProfile(PractitionerProfileId.New(), actorId, displayName, slug);
        profile.CreatedAtUtc = DateTimeOffset.UtcNow;
        profile.AddDomainEvent(new PractitionerProfileCreated(actorId, profile.Id, displayName, DateTimeOffset.UtcNow));

        return profile;
    }

    public void SetSlug(PractitionerSlug slug)
    {
        if (Status == PractitionerStatus.Deleted)
            throw new InvalidOperationException("practitioner.profile_deleted");

        Slug = slug;
    }

    public void Activate()
    {
        if (Status != PractitionerStatus.Draft)
            throw new InvalidOperationException("practitioner.profile_not_in_draft");

        if (_disciplines.Count == 0)
            throw new InvalidOperationException("practitioner.at_least_one_discipline_required");

        Status = PractitionerStatus.Active;
        AddDomainEvent(new PractitionerProfileActivated(ActorId, Id, DateTimeOffset.UtcNow));
    }

    public void Suspend(string reasonCode)
    {
        if (string.IsNullOrWhiteSpace(reasonCode))
            throw new InvalidOperationException("practitioner.reason_code_required");

        if (Status is not (PractitionerStatus.Draft or PractitionerStatus.Active))
            throw new InvalidOperationException("practitioner.profile_cannot_be_suspended");

        Status = PractitionerStatus.Suspended;
        AddDomainEvent(new PractitionerProfileSuspended(ActorId, Id, reasonCode, DateTimeOffset.UtcNow));
    }

    public void Delete()
    {
        if (Status == PractitionerStatus.Deleted)
            throw new InvalidOperationException("practitioner.profile_already_deleted");

        Status = PractitionerStatus.Deleted;
        AddDomainEvent(new PractitionerProfileDeleted(ActorId, Id, DateTimeOffset.UtcNow));
    }

    public void SetAvatar(MediaRef avatar)
    {
        EnsureNotDeleted();

        if (avatar.IsEmpty)
            throw new InvalidOperationException("practitioner.avatar_invalid");

        Avatar = avatar;
    }

    public void ClearAvatar()
    {
        EnsureNotDeleted();
        Avatar = null;
    }

    public void SetLocation(Location location)
    {
        EnsureNotDeleted();
        Location = location;
        AddDomainEvent(new PractitionerLocationSet(ActorId, Id, location.City, DateTimeOffset.UtcNow));
    }

    public void ClearLocation()
    {
        EnsureNotDeleted();
        Location = null;
    }

    public void AddDiscipline(PractitionerDiscipline discipline)
    {
        EnsureNotDeleted();

        if (_disciplines.Contains(discipline))
            throw new InvalidOperationException("practitioner.discipline_already_added");

        _disciplines.Add(discipline);
        AddDomainEvent(new DisciplineAdded(ActorId, Id, discipline, DateTimeOffset.UtcNow));
    }

    public void SetDisciplines(IReadOnlyList<PractitionerDiscipline> disciplines)
    {
        EnsureNotDeleted();
        if (disciplines.Count == 0)
            throw new InvalidOperationException("practitioner.at_least_one_discipline_required");

        _disciplines.Clear();
        _disciplines.AddRange(disciplines);
        foreach (var d in _disciplines)
            AddDomainEvent(new DisciplineAdded(ActorId, Id, d, DateTimeOffset.UtcNow));
    }

    public void RemoveDiscipline(string disciplineName)
    {
        EnsureNotDeleted();

        var discipline = _disciplines.FirstOrDefault(d =>
            string.Equals(d.Name, disciplineName, StringComparison.OrdinalIgnoreCase));

        if (discipline == default)
            throw new InvalidOperationException("practitioner.discipline_not_found");

        if (_disciplines.Count == 1 && Status == PractitionerStatus.Active)
            throw new InvalidOperationException("practitioner.cannot_remove_last_discipline_while_active");

        _disciplines.Remove(discipline);
        AddDomainEvent(new DisciplineRemoved(ActorId, Id, discipline, DateTimeOffset.UtcNow));
    }

    public void AddGalleryItem(MediaRef item)
    {
        EnsureNotDeleted();

        if (item.IsEmpty)
            throw new InvalidOperationException("practitioner.gallery_item_invalid");

        if (_gallery.Count >= MaxGalleryItems)
            throw new InvalidOperationException("practitioner.gallery_full");

        if (_gallery.Any(g => g.Key == item.Key))
            throw new InvalidOperationException("practitioner.gallery_item_exists");

        _gallery.Add(item);
    }

    public void RemoveGalleryItem(MediaRef item)
    {
        EnsureNotDeleted();

        var existing = _gallery.FirstOrDefault(g => g.Key == item.Key);
        if (existing.IsEmpty)
            throw new InvalidOperationException("practitioner.gallery_item_not_found");

        _gallery.Remove(existing);
    }

    private void EnsureNotDeleted()
    {
        if (Status == PractitionerStatus.Deleted)
            throw new InvalidOperationException("practitioner.profile_deleted");
    }

    private void AddDomainEvent(object domainEvent) => _domainEvents.Add(domainEvent);
}
