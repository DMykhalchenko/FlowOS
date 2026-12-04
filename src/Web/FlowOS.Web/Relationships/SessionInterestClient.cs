// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;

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

    // The acting practitioner's own Open requests, soonest window first, each already carrying the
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

// Which party is reading one request (canon SessionInterestDetail → API). One aggregate, two viewers: the sheet
// names the OTHER party and offers only the acts THIS party may make.
public enum SessionInterestSide
{
    Practitioner,
    Student,
}

// ADR-0014 (#2454/#3154): resolves the handler from a fresh DI child scope per call, so overlapping
// calls on the same Blazor circuit never share (and race on) the one circuit-scoped DbContext.
public sealed class SessionInterestClient : ISessionInterestClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public SessionInterestClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<SessionInterestRequestId> RequestAsync(
        PlatformActorId studentId,
        PlatformActorId practitionerId,
        DateTimeOffset windowStartsAt,
        SessionFormat format,
        string? note,
        TenantId? studioHint,
        string? discipline,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<RequestSessionInterestHandler>();
        // «Коли» of the one «Шукаю» shape (#12147 layer 2a): the day and time the sheet's instant falls on, read in the zone the
        // request is shown in.
        var when = SeekWhen.At(windowStartsAt, scope.ServiceProvider.GetRequiredService<StudioTime>().Zone);
        return await handler.HandleAsync(
            new RequestSessionInterestCommand(studentId, practitionerId, windowStartsAt, when, format, note, studioHint, discipline),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<SessionInterestInboxRow>> GetInboxAsync(
        PlatformActorId practitionerId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var requests = await sp.GetRequiredService<GetPractitionerOpenInterestRequestsHandler>()
            .HandleAsync(new GetPractitionerOpenInterestRequestsQuery(practitionerId), cancellationToken).ConfigureAwait(false);
        if (requests.Count == 0)
            return [];

        // Sequential, not Task.WhenAll: both repositories may share one scoped context (#2953).
        var students = sp.GetRequiredService<IStudentProfileRepository>();
        var tenants = sp.GetRequiredService<ITenantRepository>();
        var studentNames = new Dictionary<PlatformActorId, string?>();
        var studioNames = new Dictionary<Guid, string?>();
        var rows = new List<SessionInterestInboxRow>(requests.Count);

        foreach (var request in requests)
        {
            if (!studentNames.TryGetValue(request.StudentId, out var studentName))
            {
                var profile = await students.FindByActorAsync(request.StudentId, cancellationToken).ConfigureAwait(false);
                studentNames[request.StudentId] = studentName = profile?.DisplayName;
            }

            string? studioName = null;
            if (request.StudioHintId is { } hint && !studioNames.TryGetValue(hint, out studioName))
            {
                var tenant = await tenants.FindAsync(new TenantId(hint), cancellationToken).ConfigureAwait(false);
                studioNames[hint] = studioName = tenant?.Name;
            }

            rows.Add(new SessionInterestInboxRow(request, studentName, studioName));
        }

        return rows;
    }

    public async Task<IReadOnlyList<SessionInterestInboxRow>> GetOwnAsync(
        PlatformActorId studentId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var requests = await sp.GetRequiredService<GetStudentInterestRequestsHandler>()
            .HandleAsync(new GetStudentInterestRequestsQuery(studentId), cancellationToken).ConfigureAwait(false);
        if (requests.Count == 0)
            return [];

        // One read for every practitioner named, not one per row (#2681's shape); an actor with no profile is
        // simply absent and the row falls back to a generic label.
        var practitioners = sp.GetRequiredService<IPractitionerProfileRepository>();
        var profiles = await practitioners
            .GetByActorIdsAsync([.. requests.Select(r => r.PractitionerId).Distinct()], cancellationToken).ConfigureAwait(false);
        var names = profiles.ToDictionary(p => p.ActorId, p => p.DisplayName);

        var tenants = sp.GetRequiredService<ITenantRepository>();
        var studioNames = new Dictionary<Guid, string?>();
        var rows = new List<SessionInterestInboxRow>(requests.Count);

        foreach (var request in requests)
        {
            string? studioName = null;
            if (request.StudioHintId is { } hint && !studioNames.TryGetValue(hint, out studioName))
            {
                var tenant = await tenants.FindAsync(new TenantId(hint), cancellationToken).ConfigureAwait(false);
                studioNames[hint] = studioName = tenant?.Name;
            }

            rows.Add(new SessionInterestInboxRow(
                request, StudentName: null, studioName, names.GetValueOrDefault(request.PractitionerId)));
        }

        return rows;
    }

    public async Task WithdrawAsync(
        PlatformActorId studentId, SessionInterestRequestId requestId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<WithdrawSessionInterestHandler>()
            .HandleAsync(new WithdrawSessionInterestCommand(studentId, requestId), cancellationToken).ConfigureAwait(false);
    }

    public async Task AcknowledgeAsync(
        PlatformActorId practitionerId, SessionInterestRequestId requestId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AcknowledgeSessionInterestHandler>()
            .HandleAsync(new AcknowledgeSessionInterestCommand(practitionerId, requestId), cancellationToken).ConfigureAwait(false);
    }

    public async Task DeclineAsync(
        PlatformActorId practitionerId, SessionInterestRequestId requestId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DeclineSessionInterestHandler>()
            .HandleAsync(new DeclineSessionInterestCommand(practitionerId, requestId), cancellationToken).ConfigureAwait(false);
    }

    public async Task LinkSessionAsync(
        PlatformActorId practitionerId, SessionInterestRequestId requestId, Guid sessionId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<LinkSessionInterestToSessionHandler>()
            .HandleAsync(new LinkSessionInterestToSessionCommand(practitionerId, requestId, sessionId), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PlatformActorId?> FindStudentOfOwnRequestAsync(
        PlatformActorId practitionerId, SessionInterestRequestId requestId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var request = await scope.ServiceProvider.GetRequiredService<ISessionInterestRequestRepository>()
            .FindAsync(requestId, cancellationToken).ConfigureAwait(false);
        return request is not null && request.PractitionerId == practitionerId ? request.StudentId : null;
    }
}
