// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Aggregates;

// Platform-scoped, directed signal: student → practitioner, «I'd like a session at this time» (TRC-INTEREST-001).
// Shaped like FollowEdge, not WaitlistEntry: no slot needs to exist, and a practitioner may teach at several
// studios (DEC-031), so there is no tenant to anchor to. The student is the source actor and owns the request.
//
// INV-REL-008 (dedup) and INV-REL-010 (spam cap) span several requests, so no single instance can hold them —
// they are enforced by the application layer and a database index (#6232), not here.
public sealed class SessionInterestRequest : IPlatformOwned, IHasDomainEvents
{
    // Free text sent from one person to another, copied into the outbox payload and shown in the practitioner's
    // inbox — so it is bounded (#6232). Enough for "mornings suit me, beginner, bad knee"; not a letter.
    public const int MaxNoteLength = 500;

    // What a request sent before the format existed reads as (#6768) — the column default in
    // AddSessionInterestRequestFormat states the same value.
    public const SessionFormat DefaultFormat = SessionFormat.Individual;

    // The discipline the student asks for, if any (D52-X29, #11658): a catalogue key (ADR-0027), checked against
    // the taxonomy by the command. Bounded here so a key never outgrows its column.
    public const int MaxDisciplineLength = 64;

    // How long an unanswered request stays open (D52-X63a, owner 04.12): counted from when it was sent, not from its
    // window — a request for «вівторок, вечір» is a wish the teacher may still answer after that Tuesday.
    public static readonly TimeSpan ExpiresAfter = TimeSpan.FromDays(30);

    private readonly List<object> _domainEvents = [];

    public SessionInterestRequestId Id { get; private set; }
    public PlatformActorId ActorId => StudentId;
    public PlatformActorId StudentId { get; private set; }
    public PlatformActorId PractitionerId { get; private set; }
    public RequestedWindow Window { get; private set; }
    public string? Note { get; private set; }
    public SessionFormat Format { get; private set; }
    public string? Discipline { get; private set; }

    // «Коли», «Де» and «Рівень» of the one «Шукаю» shape (D52-X63a, #12147 layer 2a). Held as plain columns, not EF complex
    // properties, so a later unique index can reach into them (EF cannot index a complex property's member, Booking.cs:51).
    public SeekDays WhenDays { get; private set; }
    public PartsOfDay WhenParts { get; private set; }
    public TimeOnly? WhenTime { get; private set; }
    public SeekWhen When => new(WhenDays, WhenParts, WhenTime);

    public string? PlaceCitySlug { get; private set; }
    public string? PlaceDistrictSlug { get; private set; }
    public SeekPlace? Place => PlaceCitySlug is null ? null : new SeekPlace(PlaceCitySlug, PlaceDistrictSlug);

    public SeekLevel? Level { get; private set; }

    // The studio the student named, if any — a REFERENCE, not ownership (ADR-0016's FollowedRef precedent).
    // Held as a Guid rather than a TenantId because a platform-owned aggregate carrying a TenantId-typed member
    // is exactly what PlatformScopeInvariantTests forbids, whatever the member is called.
    public Guid? StudioHintId { get; private set; }

    // The session that answers this request (#6794) — a bare Guid for the same reason StudioHintId is one:
    // Relationships holds no reference to Scheduling, and a platform-owned aggregate may not carry a typed
    // tenant-scoped member. Null until the practitioner has saved the slot the request led to.
    public Guid? LinkedSessionId { get; private set; }

    public RequestStatus Status { get; private set; }
    public DateTimeOffset RequestedAtUtc { get; private set; }

    // Stored, not derived from RequestedAtUtc: «Подовжити на 30 днів» moves it (MySeekRequestSheet).
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public DateTimeOffset? ResolvedAtUtc { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    private SessionInterestRequest() { }

    private SessionInterestRequest(
        SessionInterestRequestId id,
        PlatformActorId student,
        PlatformActorId practitioner,
        RequestedWindow window,
        SeekWhen when,
        SessionFormat format,
        string? note,
        Guid? studioHintId,
        string? discipline,
        SeekPlace? place,
        SeekLevel? level,
        DateTimeOffset now)
    {
        Id = id;
        StudentId = student;
        PractitionerId = practitioner;
        Window = window;
        WhenDays = when.Days;
        WhenParts = when.Parts;
        WhenTime = when.Time;
        PlaceCitySlug = place?.CitySlug;
        PlaceDistrictSlug = place?.DistrictSlug;
        Level = level;
        Format = format;
        Note = note;
        StudioHintId = studioHintId;
        Discipline = discipline;
        Status = RequestStatus.Open;
        RequestedAtUtc = now;
        ExpiresAtUtc = now + ExpiresAfter;
    }

    public static SessionInterestRequest Request(
        PlatformActorId student,
        PlatformActorId practitioner,
        RequestedWindow window,
        SeekWhen when,
        SessionFormat format,
        string? note,
        TenantId? studioHint,
        DateTimeOffset now,
        string? discipline = null,
        SeekPlace? place = null,
        SeekLevel? level = null)
    {
        if (student == practitioner)
            throw new InvalidOperationException("relationships.self_request_forbidden");

        // INV-REL-009
        if (window.StartsAt <= now)
            throw new InvalidOperationException("relationships.window_already_past");

        when.Validate();
        if (place is { } p && (string.IsNullOrWhiteSpace(p.CitySlug) || (p.DistrictSlug is not null && string.IsNullOrWhiteSpace(p.DistrictSlug))))
            throw new InvalidOperationException("relationships.seek_city_unknown");

        var trimmedNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (trimmedNote?.Length > MaxNoteLength)
            throw new InvalidOperationException("relationships.interest_note_too_long");

        var trimmedDiscipline = string.IsNullOrWhiteSpace(discipline) ? null : discipline.Trim();
        if (trimmedDiscipline?.Length > MaxDisciplineLength)
            throw new InvalidOperationException("relationships.interest_discipline_unknown");

        var request = new SessionInterestRequest(
            SessionInterestRequestId.New(),
            student,
            practitioner,
            window,
            when,
            format,
            trimmedNote,
            studioHint?.Value,
            trimmedDiscipline,
            place,
            level,
            now);

        request._domainEvents.Add(new SessionInterestRequested(
            request.Id, student, practitioner, window, format, request.Note, request.StudioHintId, now, request.Discipline,
            when, place, level, request.ExpiresAtUtc));
        return request;
    }

    public void Acknowledge(DateTimeOffset now)
    {
        Resolve(RequestStatus.Acknowledged, now);
        _domainEvents.Add(new SessionInterestAcknowledged(Id, StudentId, PractitionerId, now));
    }

    // The practitioner's «Підтвердити» keeps its meaning (decision 2) — it creates nothing — so the session is
    // linked afterwards, by the hand-off that saved the slot. Once only: a second session for the same request
    // would leave the student's «Інтерес» row with two answers.
    public void LinkSession(Guid sessionId, DateTimeOffset now)
    {
        if (Status != RequestStatus.Acknowledged)
            throw new InvalidOperationException("relationships.interest_request_not_acknowledged");
        if (LinkedSessionId is not null)
            throw new InvalidOperationException("relationships.interest_request_already_linked");
        if (sessionId == Guid.Empty)
            throw new InvalidOperationException("relationships.linked_session_required");

        LinkedSessionId = sessionId;
        _domainEvents.Add(new SessionInterestLinked(Id, StudentId, PractitionerId, sessionId, now));
    }

    public void Decline(DateTimeOffset now)
    {
        Resolve(RequestStatus.Declined, now);
        _domainEvents.Add(new SessionInterestDeclined(Id, StudentId, PractitionerId, now));
    }

    public void Withdraw(DateTimeOffset now)
    {
        Resolve(RequestStatus.Withdrawn, now);
        _domainEvents.Add(new SessionInterestWithdrawn(Id, StudentId, PractitionerId, now));
    }

    // «Подовжити на 30 днів» (MySeekRequestSheet): another ExpiresAfter from now. Only an open request — an expired one is
    // under «Завершені» and is sent again, not revived (MySeekRequests).
    public void Renew(DateTimeOffset now)
    {
        if (Status != RequestStatus.Open)
            throw new InvalidOperationException("relationships.interest_request_not_renewable");

        ExpiresAtUtc = now + ExpiresAfter;
        _domainEvents.Add(new SessionInterestRenewed(Id, StudentId, ExpiresAtUtc, now));
    }

    // The sweep asks this; the aggregate does not expire itself.
    public bool IsDue(DateTimeOffset now) => Status == RequestStatus.Open && now >= ExpiresAtUtc;

    // Only a request past its ExpiresAtUtc can expire — a sweep running early must not close a request the practitioner
    // can still answer.
    public void Expire(DateTimeOffset now)
    {
        EnsureOpen();
        if (now < ExpiresAtUtc)
            throw new InvalidOperationException("relationships.interest_request_not_yet_expirable");

        Resolve(RequestStatus.Expired, now);
        _domainEvents.Add(new SessionInterestExpired(Id, StudentId, PractitionerId, now));
    }

    private void Resolve(RequestStatus target, DateTimeOffset now)
    {
        EnsureOpen();
        Status = target;
        ResolvedAtUtc = now;
    }

    private void EnsureOpen()
    {
        if (Status != RequestStatus.Open)
            throw new InvalidOperationException("relationships.interest_request_not_open");
    }
}
