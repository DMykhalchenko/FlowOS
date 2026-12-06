// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Aggregates;

// «Шукаю», kind 2 (D52-X63c, TRC-INTEREST-001, #12156): a space looks for a teacher. Unlike a student's SessionInterestRequest it is
// owned by the SPACE — the subject is a studio — so it is ITenantOwned, and a host publishes it in the space's name.
//
// «At most one active request per (space, discipline)» spans several rows, so the aggregate cannot hold it: the command asks first and
// a partial unique index is the second half (the SessionInterestRequest precedent, INV-REL-008). Whether the discipline key is in the
// taxonomy is the command's question; its shape is held here.
public sealed class TeacherSeekRequest : ITenantOwned, IHasDomainEvents
{
    public const int MaxDisciplineLength = 64;

    // How long a request stays open (D52-X63c): counted from when it was published; no renewal in this decision.
    public static readonly TimeSpan ExpiresAfter = TimeSpan.FromDays(30);

    // D52-X63d (1) — a teacher who answered may write to this space while the request is open and this long after it ends.
    public static readonly TimeSpan WriteBasisAfterEnd = TimeSpan.FromDays(30);

    // The demand count from «Попит» a host may attach; a bounded number, not a claim the aggregate can check.
    public const int MaxDemandCount = 10_000;

    private readonly List<object> _domainEvents = [];

    public TeacherSeekRequestId Id { get; private set; }
    public TenantId TenantId { get; private set; }

    // The host who published it in the space's name: kept for the audit trail, never shown on the public page.
    public PlatformActorId PublishedBy { get; private set; }
    public string Discipline { get; private set; } = string.Empty;

    // Days and a part of the day only (D52-X63c): a space does not name a minute.
    public SeekDays WhenDays { get; private set; }
    public PartsOfDay WhenParts { get; private set; }
    public SeekWhen When => new(WhenDays, WhenParts, null);

    public SessionFormat Format { get; private set; }
    public TeacherSeekArrangement Arrangement { get; private set; }
    public int? DemandCount { get; private set; }

    public TeacherSeekRequestStatus Status { get; private set; }
    public DateTimeOffset PublishedAtUtc { get; private set; }
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public DateTimeOffset? ResolvedAtUtc { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    private TeacherSeekRequest() { }

    public static TeacherSeekRequest Publish(
        TenantId tenantId,
        PlatformActorId publishedBy,
        string discipline,
        SeekWhen when,
        SessionFormat format,
        TeacherSeekArrangement arrangement,
        int? demandCount,
        DateTimeOffset now)
    {
        var trimmed = discipline?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > MaxDisciplineLength)
            throw new InvalidOperationException("relationships.interest_discipline_unknown");

        ValidateTerms(when, arrangement, demandCount);

        var request = new TeacherSeekRequest
        {
            Id = TeacherSeekRequestId.New(),
            TenantId = tenantId,
            PublishedBy = publishedBy,
            Discipline = trimmed,
            WhenDays = when.Days,
            WhenParts = when.Parts,
            Format = format,
            Arrangement = arrangement,
            DemandCount = demandCount,
            Status = TeacherSeekRequestStatus.Open,
            PublishedAtUtc = now,
            ExpiresAtUtc = now + ExpiresAfter,
        };

        request._domainEvents.Add(new TeacherSeekRequestPublished(request.Id, tenantId, trimmed, request.ExpiresAtUtc, now));
        return request;
    }

    // «Змінити» (board LeadersSeek): the terms change, the discipline does not — another discipline is another request. The 30 days are not moved.
    public void Change(SeekWhen when, SessionFormat format, TeacherSeekArrangement arrangement, int? demandCount, DateTimeOffset now)
    {
        if (!IsOpenAt(now))
            throw new InvalidOperationException("relationships.teacher_seek_not_open");

        ValidateTerms(when, arrangement, demandCount);
        WhenDays = when.Days;
        WhenParts = when.Parts;
        Format = format;
        Arrangement = arrangement;
        DemandCount = demandCount;
    }

    // «Подовжити» (board LeadersSeek): another ExpiresAfter from now. Only an open request; one past its expiry is not revived — it is published again.
    public void Renew(DateTimeOffset now)
    {
        if (!IsOpenAt(now))
            throw new InvalidOperationException("relationships.teacher_seek_not_open");

        ExpiresAtUtc = now + ExpiresAfter;
    }

    private static void ValidateTerms(SeekWhen when, TeacherSeekArrangement arrangement, int? demandCount)
    {
        when.Validate();
        if (when.Time is not null)
            throw new InvalidOperationException("relationships.seek_when_ambiguous");

        if (!Enum.IsDefined(arrangement))
            throw new InvalidOperationException("relationships.teacher_seek_arrangement_unknown");

        if (demandCount is < 0 or > MaxDemandCount)
            throw new InvalidOperationException("relationships.teacher_seek_demand_count_invalid");
    }

    // A request past its ExpiresAtUtc that the sweep has not reached yet is no longer answerable.
    public bool IsOpenAt(DateTimeOffset now) => Status == TeacherSeekRequestStatus.Open && now < ExpiresAtUtc;

    // When the request stopped answering: the day it was withdrawn, otherwise its expiry (not the sweep's later tick, which would stretch the window).
    public DateTimeOffset EndedAtUtc => Status == TeacherSeekRequestStatus.Withdrawn && ResolvedAtUtc is { } withdrawn && withdrawn < ExpiresAtUtc ? withdrawn : ExpiresAtUtc;

    // The write basis of a teacher who responded: open requests and the 30 days after the end, to the instant.
    public bool KeepsWriteBasisAt(DateTimeOffset now) => now <= EndedAtUtc + WriteBasisAfterEnd;

    // The sweep asks this; the aggregate does not expire itself.
    public bool IsDue(DateTimeOffset now) => Status == TeacherSeekRequestStatus.Open && now >= ExpiresAtUtc;

    public void Withdraw(DateTimeOffset now)
    {
        EnsureOpen();
        Resolve(TeacherSeekRequestStatus.Withdrawn, now);
        _domainEvents.Add(new TeacherSeekRequestWithdrawn(Id, TenantId, now));
    }

    // Only a request past its ExpiresAtUtc can expire: a sweep running early must not close one a teacher can still answer.
    public void Expire(DateTimeOffset now)
    {
        EnsureOpen();
        if (now < ExpiresAtUtc)
            throw new InvalidOperationException("relationships.teacher_seek_not_yet_expirable");

        Resolve(TeacherSeekRequestStatus.Expired, now);
        _domainEvents.Add(new TeacherSeekRequestExpired(Id, TenantId, now));
    }

    private void Resolve(TeacherSeekRequestStatus target, DateTimeOffset now)
    {
        Status = target;
        ResolvedAtUtc = now;
    }

    private void EnsureOpen()
    {
        if (Status != TeacherSeekRequestStatus.Open)
            throw new InvalidOperationException("relationships.teacher_seek_not_open");
    }
}
