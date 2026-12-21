// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Web.Relationships;

// #6292 — the student entry point: RequestSessionInterestCommand (#6232) had no caller until this.
// #6236 — and the practitioner's end of it: the inbox read and the two answers.
public interface ISessionInterestClient
{
    Task<SessionInterestRequestId> RequestAsync(
        PlatformActorId studentId,
        PlatformActorId practitionerId,
        DateTimeOffset windowStartsAt,
        SessionFormat format,
        string? note,
        TenantId? studioHint,
        string? discipline,
        CancellationToken cancellationToken);

    // The acting practitioner's own Open requests, newest sent first, each already carrying the
    // requester's public name and the hinted studio's name — the Web layer never shows a raw actor id.
    Task<IReadOnlyList<SessionInterestInboxRow>> GetInboxAsync(PlatformActorId practitionerId, CancellationToken cancellationToken);

    // The acting student's OWN requests, every status, newest-sent first (#6237) — a resolved request is still an
    // answer the student is waiting to read. Each row carries the practitioner's public name.
    Task<IReadOnlyList<SessionInterestInboxRow>> GetOwnAsync(PlatformActorId studentId, CancellationToken cancellationToken);

    Task WithdrawAsync(PlatformActorId studentId, SessionInterestRequestId requestId, CancellationToken cancellationToken);

    Task AcknowledgeAsync(PlatformActorId practitionerId, SessionInterestRequestId requestId, CancellationToken cancellationToken);

    Task DeclineAsync(PlatformActorId practitionerId, SessionInterestRequestId requestId, CancellationToken cancellationToken);

    // #6769 — records the slot the practitioner saved from the prefilled create form as the session that answers
    // the request. The Web hand-off composes Scheduling and Relationships; neither module references the other.
    Task LinkSessionAsync(PlatformActorId practitionerId, SessionInterestRequestId requestId, Guid sessionId, CancellationToken cancellationToken);

    // #11818 — the student of a request addressed to THIS practitioner, whatever its status (the create form is opened from an acknowledged one), or null when
    // there is no such request. A person who asked for a session need not have a student profile, so the request — not the profile — is what names them.
    Task<PlatformActorId?> FindStudentOfOwnRequestAsync(PlatformActorId practitionerId, SessionInterestRequestId requestId, CancellationToken cancellationToken)
        => Task.FromResult<PlatformActorId?>(null);
}

// One inbox row: the request plus the two names the sheet needs and the aggregate does not carry. Both are
// null when unresolvable, and the caller falls back to a localized generic — never to an id.
public sealed record SessionInterestInboxRow(
    SessionInterestRequestDto Request, string? StudentName, string? StudioName, string? PractitionerName = null);
