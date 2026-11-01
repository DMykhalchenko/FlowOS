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

    // DEC-153 piece 1 — the student's own choice of what teachers with an OPEN channel may see
    // (TeacherStudentEdge.IsChannelOpen). Deliberately NOT sourced from the account's own phone/email
    // (DEC-153 decision #2): an account contact that exists is not thereby disclosable.
    public TeacherContactDisclosureKind TeacherContactDisclosureKind => (DisclosedTeacherPhone.HasValue, DisclosedTeacherEmail.HasValue) switch
    {
        (true, true) => TeacherContactDisclosureKind.Both,
        (true, false) => TeacherContactDisclosureKind.Phone,
        (false, true) => TeacherContactDisclosureKind.Email,
        _ => TeacherContactDisclosureKind.None,
    };
    public PhoneNumber? DisclosedTeacherPhone { get; private set; }
    public Email? DisclosedTeacherEmail { get; private set; }

    // DEC-391 — the student's choice of whether teachers with an OPEN channel see the account's own phone / e-mail. On for
    // a new profile (accepted at sign-up); an existing profile keeps what it had disclosed. The VALUE is the account's, read
    // where it is shown — these flags hold only the choice, so a later edit in «Безпека» changes what teachers see.
    public bool ShareContactPhone { get; private set; }
    public bool ShareContactEmail { get; private set; }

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

    public void SetLocation(Location location)
    {
        Location = location;
        AddDomainEvent(new StudentLocationSet(ActorId, Id, location.City, DateTimeOffset.UtcNow));
    }

    // DEC-170 — each channel is independent: Phone/Email set that one channel (a blank value clears it, an
    // invalid one is refused) and never touch the other; None clears both. Both is a result, not an argument.
    // Idempotent and always raises the event, since a caller's retry should observe its own write succeed
    // (mirrors TeacherStudentEdge.RevokeChannel).
    public void SetTeacherContactDisclosure(TeacherContactDisclosureKind channel, string? rawValue)
    {
        switch (channel)
        {
            case TeacherContactDisclosureKind.None:
                DisclosedTeacherPhone = null;
                DisclosedTeacherEmail = null;
                break;

            case TeacherContactDisclosureKind.Phone:
                if (string.IsNullOrWhiteSpace(rawValue))
                    DisclosedTeacherPhone = null;
                else if (PhoneNumber.TryCreate(rawValue, out var phone))
                    DisclosedTeacherPhone = phone;
                else
                    throw new InvalidOperationException("student.teacher_contact_phone_invalid");
                break;

            case TeacherContactDisclosureKind.Email:
                if (string.IsNullOrWhiteSpace(rawValue))
                    DisclosedTeacherEmail = null;
                else if (Email.TryCreate(rawValue, out var email))
                    DisclosedTeacherEmail = email;
                else
                    throw new InvalidOperationException("student.teacher_contact_email_invalid");
                break;

            default:
                throw new InvalidOperationException("student.teacher_contact_kind_invalid");
        }

        AddDomainEvent(new StudentTeacherContactDisclosureSet(ActorId, Id, TeacherContactDisclosureKind, DateTimeOffset.UtcNow));
    }

    // DEC-391 — one switch per channel beside the phone / e-mail in «Безпека». Idempotent, and raises the event only when the
    // stored value changes. The per-teacher override (TeacherStudentEdge) can only narrow what this allows, never widen it.
    public void SetContactShared(TeacherContactDisclosureKind channel, bool shared, DateTimeOffset now)
    {
        switch (channel)
        {
            case TeacherContactDisclosureKind.Phone:
                if (ShareContactPhone == shared) return;
                ShareContactPhone = shared;
                break;
            case TeacherContactDisclosureKind.Email:
                if (ShareContactEmail == shared) return;
                ShareContactEmail = shared;
                break;
            default:
                throw new InvalidOperationException("student.teacher_contact_kind_invalid");
        }

        AddDomainEvent(new StudentContactSharingSet(ActorId, Id, channel, shared, now));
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
