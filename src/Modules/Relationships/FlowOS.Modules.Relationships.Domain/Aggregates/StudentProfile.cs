// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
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

    // DEC-391 — the student's choice of whether teachers with an OPEN channel see the account's own phone / e-mail. On for
    // a new profile (accepted at sign-up); an existing profile keeps what it had disclosed. The VALUE is the account's, read
    // where it is shown — these flags hold only the choice, so a later edit in «Безпека» changes what teachers see.
    public bool ShareContactPhone { get; private set; }
    public bool ShareContactEmail { get; private set; }

    // D52-V1 (#11042) — the same switch speaks for the SPACES where the person trains: a space reads the account's contact under these two, with no edge. On for every profile
    // (a space already saw the phone from its record, DEC-032, so nothing is taken away); the e-mail starts off for a profile that existed before, because no space ever saw it.
    // Separate from the teacher flags because DEC-391 item 5 keeps an old account's teacher choice as it was. Behind Release.Account.SpaceContactSharing; with it off nothing reads them.
    public bool ShareContactPhoneWithSpaces { get; private set; }
    public bool ShareContactEmailWithSpaces { get; private set; }

    // DEC-422 item 7 (D52-V4, D52-X7b): the one-time offer to show the contact to the person's teachers. null = never offered; the state never goes back, so a person is asked ONCE.
    public ContactOfferState? ContactOffer { get; private set; }

    // D52-X7c (owner, 2026-11-23): an offer nobody answers lapses after thirty days and counts as declined — it is never made again, and its row does not stand in «Потребує дії» for good.
    public static readonly TimeSpan ContactOfferExpiresAfter = TimeSpan.FromDays(30);

    // When the offer was made: what the thirty days are counted from. null until it is.
    public DateTimeOffset? ContactOfferedAtUtc { get; private set; }

    // The DEC-391 migration moment: a profile created before it was given no choice when it was made (item 7 of DEC-422).
    public static readonly DateTimeOffset ContactOfferCutoffUtc = new(2026, 11, 1, 7, 20, 15, TimeSpan.Zero);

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
        var name = NormalizeDisplayName(displayName);

        var profile = new StudentProfile(StudentProfileId.New(), actorId, name)
        {
            ShareContactPhone = true,
            ShareContactEmail = true,
            ShareContactPhoneWithSpaces = true,
            ShareContactEmailWithSpaces = true,
        };
        profile.CreatedAtUtc = DateTimeOffset.UtcNow;
        profile.AddDomainEvent(new StudentProfileProvisioned(actorId, profile.Id, name, DateTimeOffset.UtcNow));
        return profile;
    }

    // #3887 — mirrors PractitionerProfile.SetDisplayName: the name was set once at Provision and never
    // editable again.
    public void SetDisplayName(string displayName)
    {
        DisplayName = NormalizeDisplayName(displayName);
        AddDomainEvent(new StudentDisplayNameSet(ActorId, Id, DisplayName, DateTimeOffset.UtcNow));
    }

    // #5217 — the aggregate is the only place every door passes through, so the column's bound is
    // enforced here rather than at each Web handler. Checked on the TRIMMED value, the one that gets
    // stored: a name that fits only because of its padding must not reach a varchar(200) insert, which
    // fails as a DbUpdateException — a 500 — instead of a refusal anyone can act on.
    private static string NormalizeDisplayName(string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
            throw new InvalidOperationException("student.display_name_required");

        var normalized = displayName.Trim();
        if (normalized.Length > ProfileDisplayName.MaxLength)
            throw new InvalidOperationException("student.display_name_too_long");

        // #5806 — mirrors PractitionerProfile's own guard (#5737): a value shaped like an email
        // address is contact data, not a name, and this DisplayName is read by other actors (a host
        // resolving a booking/reminder recipient's name, #2514). This refuses NEW writes only — a row
        // written before this guard existed needs a read-side repair instead (PublicDisplayName.Sanitize).
        if (PublicDisplayName.LooksLikeEmail(normalized))
            throw new InvalidOperationException("student.display_name_looks_like_email");

        return normalized;
    }

    // #5318 — mirrors PractitionerProfile.SetDisciplines: a profile grandfathered above the cap still
    // reads fine (nothing runs on materialization), and a save that would still exceed the cap is
    // refused rather than silently trimmed.
    public void SetDisciplinePreferences(IReadOnlyList<string> disciplines)
    {
        if (disciplines.Count == 0)
            throw new InvalidOperationException("student.at_least_one_discipline_required");

        if (disciplines.Count > DisciplineSelectionLimit.Max)
            throw new InvalidOperationException("student.too_many_disciplines");

        DisciplinePreferences = [.. disciplines];
        OnboardingSkipped = false;
        AddDomainEvent(new StudentDisciplinePreferencesSet(ActorId, Id, DisciplinePreferences, DateTimeOffset.UtcNow));
    }

    // #7673 (R8, F11) — the person's account was erased: the profile stays as a row (the edges and the offers that point at its id keep their shape) and stops describing them. The name reads as the erased
    // account, the declared disciplines (and, once the audiences are unlocked, the audiences) and the city go, and nothing is shared with anyone. Idempotent — the outbox delivers at least once.
    public const string ErasedDisplayName = "Видалений обліковий запис";

    // The one-time contact offer must never reach an erased account: a profile made before ContactOfferCutoffUtc with both teacher channels closed is exactly what the sweep offers to, and Erase closes them. So a never-made
    // offer becomes Declined (never made), and a Pending one expires now — the event closes its «Потребує дії» row as lapsed.
    public void Erase(DateTimeOffset now)
    {
        DisplayName = ErasedDisplayName;
        DisciplinePreferences = [];
        Location = null;
        ShareContactPhone = false;
        ShareContactEmail = false;
        ShareContactPhoneWithSpaces = false;
        ShareContactEmailWithSpaces = false;

        if (ContactOffer == ContactOfferState.Pending)
            ExpireContactOffer(now);
        else if (ContactOffer is null)
            ContactOffer = ContactOfferState.Declined;
    }

    public void SetLocation(Location location)
    {
        Location = location;
        AddDomainEvent(new StudentLocationSet(ActorId, Id, location.City, DateTimeOffset.UtcNow));
    }

    // DEC-391 — one switch per channel beside the phone / e-mail in «Безпека». Idempotent, and raises the event only when a stored value changes. The per-teacher override
    // (TeacherStudentEdge) can only narrow what this allows, never widen it. D52-V1: with withSpaces the same choice is written to the spaces' flag of that channel too — the one switch.
    public void SetContactShared(TeacherContactDisclosureKind channel, bool shared, DateTimeOffset now, bool withSpaces = false)
    {
        bool changed;
        switch (channel)
        {
            case TeacherContactDisclosureKind.Phone:
                changed = ShareContactPhone != shared || (withSpaces && ShareContactPhoneWithSpaces != shared);
                ShareContactPhone = shared;
                if (withSpaces) ShareContactPhoneWithSpaces = shared;
                break;
            case TeacherContactDisclosureKind.Email:
                changed = ShareContactEmail != shared || (withSpaces && ShareContactEmailWithSpaces != shared);
                ShareContactEmail = shared;
                if (withSpaces) ShareContactEmailWithSpaces = shared;
                break;
            default:
                throw new InvalidOperationException("student.teacher_contact_kind_invalid");
        }

        if (changed)
            AddDomainEvent(new StudentContactSharingSet(ActorId, Id, channel, shared, now));
    }

    // D52-X7b: one switch per channel AND audience. Writes only the SPACES' flag of the channel; the teachers' flag stays as it is. Raises the event only when the stored value changes.
    public void SetContactSharedWithSpaces(TeacherContactDisclosureKind channel, bool shared, DateTimeOffset now)
    {
        bool changed;
        switch (channel)
        {
            case TeacherContactDisclosureKind.Phone:
                changed = ShareContactPhoneWithSpaces != shared;
                ShareContactPhoneWithSpaces = shared;
                break;
            case TeacherContactDisclosureKind.Email:
                changed = ShareContactEmailWithSpaces != shared;
                ShareContactEmailWithSpaces = shared;
                break;
            default:
                throw new InvalidOperationException("student.teacher_contact_kind_invalid");
        }

        if (changed)
            AddDomainEvent(new StudentContactSharingSet(ActorId, Id, channel, shared, now, ForSpaces: true));
    }

    // Who the offer is for (D52-X7b): an active profile created before the DEC-391 migration whose channels FOR TEACHERS are both closed, and that was never offered. The spaces' flags are NOT part of it.
    public bool IsEligibleForContactOffer =>
        ContactOffer is null && Status == StudentStatus.Active && CreatedAtUtc < ContactOfferCutoffUtc && !ShareContactPhone && !ShareContactEmail;

    // «Once per account»: does nothing (false) unless the person was never offered and is eligible. The sweep calls it for every candidate and the aggregate decides.
    public bool OfferContactOnce(DateTimeOffset now)
    {
        if (!IsEligibleForContactOffer)
            return false;

        ContactOffer = ContactOfferState.Pending;
        ContactOfferedAtUtc = now;
        AddDomainEvent(new StudentContactOfferMade(ActorId, Id, now));
        return true;
    }

    // The sweep asks this; the aggregate does not expire itself.
    public bool IsContactOfferDue(DateTimeOffset now) =>
        ContactOffer == ContactOfferState.Pending && ContactOfferedAtUtc is { } offered && now >= offered + ContactOfferExpiresAfter;

    // Nobody answered in ContactOfferExpiresAfter: it counts as «Не зараз» — the state is Declined, so the offer is never made again — but the event says it lapsed, so the row closes as lapsed and not as put off by the person.
    public void ExpireContactOffer(DateTimeOffset now)
    {
        EnsureOfferPending();
        ContactOffer = ContactOfferState.Declined;
        AddDomainEvent(new StudentContactOfferExpired(ActorId, Id, now));
    }

    // «Не зараз»: never asks again.
    public void DeclineContactOffer(DateTimeOffset now)
    {
        EnsureOfferPending();
        ContactOffer = ContactOfferState.Declined;
        AddDomainEvent(new StudentContactOfferDeclined(ActorId, Id, now));
    }

    // «Показати»: turns on the chosen channels FOR TEACHERS ONLY — the spaces' switches are not touched (D52-X7b). At least one channel: opening nothing is «Не зараз».
    public void AcceptContactOffer(bool phone, bool email, DateTimeOffset now)
    {
        EnsureOfferPending();
        if (!phone && !email)
            throw new InvalidOperationException("relationships.contact_ask_channel_required");

        if (phone) ShareContactPhone = true;
        if (email) ShareContactEmail = true;
        ContactOffer = ContactOfferState.Opened;
        AddDomainEvent(new StudentContactOfferOpened(ActorId, Id, phone, email, now));
    }

    private void EnsureOfferPending()
    {
        if (ContactOffer != ContactOfferState.Pending)
            throw new InvalidOperationException("relationships.contact_offer_not_pending");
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
