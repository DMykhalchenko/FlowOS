// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Privacy;

/// <summary>
/// The operator's view of privacy requests (#3860) — everything still open, plus what was resolved
/// recently enough to answer "did I already do this one?".
/// </summary>
/// <remarks>
/// Resolved rows are windowed rather than unbounded because this list has no pagination: a queue that
/// grows forever stops being a queue. The window is generous on purpose — a GDPR deadline is measured in
/// weeks, so a fortnight-old completion is still live context for whoever is on duty.
/// </remarks>
public sealed record GetPrivacyRequestQueueQuery(DateTimeOffset Now);

/// <summary>
/// One row of the operator queue. Unlike <see cref="PrivacyRequestStatusDto"/> — which is read by an
/// anonymous caller holding only a confirmation code and so names nobody — this one identifies the
/// subject, because acting on the request is impossible without knowing whose data it is.
/// </summary>
public sealed record PrivacyRequestQueueItem(
    Guid Id,
    Guid SubjectActorId,
    string? SubjectEmail,
    string RequestType,
    string Status,
    DateTimeOffset RequestedAtUtc,
    string? ResolvedBy,
    DateTimeOffset? ResolvedAtUtc,
    string? ResolutionNote,
    string? ArtifactReference,
    IReadOnlyList<PrivacyRequestStepItem>? Steps = null,
    DateTimeOffset? SpacesRemindedAtUtc = null);

// DEC-303 (#7556): one step as the operator sees it. Kind is the enum name; Done of Total is the «N of M» of the spaces step.
public sealed record PrivacyRequestStepItem(string Kind, string Actor, DateTimeOffset AtUtc, int Done, int Total);

public sealed class GetPrivacyRequestQueueQueryHandler
{
    // A privacy request is rare and the resolved tail is only context, so one page is the whole surface.
    public const int Limit = 200;
    private static readonly TimeSpan ResolvedWindow = TimeSpan.FromDays(30);

    private readonly IPrivacyRequestRepository _repository;

    public GetPrivacyRequestQueueQueryHandler(IPrivacyRequestRepository repository) => _repository = repository;

    public Task<IReadOnlyList<PrivacyRequestQueueItem>> HandleAsync(
        GetPrivacyRequestQueueQuery query, CancellationToken cancellationToken)
        => _repository.GetQueueAsync(query.Now - ResolvedWindow, Limit, cancellationToken);
}
