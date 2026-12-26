// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Modules.Platform.Application.Privacy;

public sealed record GetMyPrivacyRequestsQuery(PlatformActorId ActorId);

/// <summary>
/// A person's own privacy request.
/// </summary>
/// <remarks>
/// Carries <c>ResolvedAtUtc</c> but deliberately NOT the operator's name or their resolution note
/// (#3860). The note is an internal audit record written as working shorthand — "erased from CRM and
/// Booking" — and a field that is simultaneously an audit trail and a message to the requester would be
/// neither: an operator cannot write freely if it is read by the subject, and cannot be precise if it is
/// not. The grounds for a refusal reach the person out of band, which is what the copy promises.
/// </remarks>
public sealed record PrivacyRequestDto(
    Guid Id, string RequestType, string Status, DateTimeOffset RequestedAtUtc, DateTimeOffset? ResolvedAtUtc,
    IReadOnlyList<PrivacyRequestStepView>? Steps = null, bool SpacesReminded = false)
{
    public static PrivacyRequestDto From(PrivacyRequest r) =>
        new(r.Id.Value, r.RequestType.ToString(), r.Status.ToString(), r.RequestedAtUtc, r.ResolvedAtUtc,
            [.. r.Steps.Select(s => new PrivacyRequestStepView(s.Kind.ToString(), s.AtUtc, s.Done, s.Total))],
            r.SpacesRemindedAtUtc is not null);

    // DEC-326 (D38-D2): the person sees the STEPS of their own request — what was done, when, and the N of M of the spaces — and never
    // who did it: the operator's name is the audit's, not the requester's.
    public bool SpacesNotified => Steps?.Any(s => s.Kind == nameof(PrivacyRequestStepKind.SpacesNotified)) == true;

    // «Скасувати запит» — only an open deletion, and only until the first space is told.
    public bool CanCancel => RequestType == nameof(PrivacyRequestType.AccountDeletion)
        && Status == nameof(PrivacyRequestStatus.Requested) && !SpacesNotified && !SpacesReminded;
}

public sealed record PrivacyRequestStepView(string Kind, DateTimeOffset AtUtc, int Done, int Total);

public sealed class GetMyPrivacyRequestsQueryHandler
{
    private readonly IPrivacyRequestRepository _repository;
    public GetMyPrivacyRequestsQueryHandler(IPrivacyRequestRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<PrivacyRequestDto>> HandleAsync(GetMyPrivacyRequestsQuery query, CancellationToken cancellationToken)
    {
        var requests = await _repository.GetAllByActorAsync(query.ActorId, cancellationToken).ConfigureAwait(false);
        return [.. requests.OrderByDescending(r => r.RequestedAtUtc).Select(PrivacyRequestDto.From)];
    }
}
