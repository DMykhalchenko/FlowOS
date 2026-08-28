// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Modules.Platform.Application.Privacy;

/// <summary>
/// Requests still open that have been waiting long enough to escalate, and that have not been escalated
/// yet (#4621).
/// </summary>
/// <remarks>
/// <para>A different question from <see cref="GetUnalertedPrivacyRequestsQuery"/>, which asks whether
/// anybody has been told RECENTLY. This one asks whether the request is running out of time. The routine
/// reminder repeats forever on a cadence and is answered by silence-so-far; the escalation happens once,
/// on an age crossing, and is answered by <see cref="PrivacyRequest.EscalatedAtUtc"/>.</para>
///
/// <para><paramref name="RequestedBefore"/> is the age threshold expressed as an instant — the caller
/// subtracts the escalation age from now, so the relationship between the signal and the promise it
/// protects stays in one place (<c>PrivacyResponseDeadlines</c>) rather than being re-derived here.</para>
/// </remarks>
public sealed record GetPrivacyRequestsAwaitingEscalationQuery(DateTimeOffset RequestedBefore);

/// <summary>The little an escalation needs: which request, what obligation, and since when.</summary>
public sealed record PrivacyRequestAwaitingEscalation(
    PrivacyRequestId Id,
    PrivacyRequestType RequestType,
    DateTimeOffset RequestedAtUtc);

public sealed class GetPrivacyRequestsAwaitingEscalationQueryHandler
{
    // The same bound, for the same reason, as the reminder sweep's: an open privacy request is rare, and
    // whatever this tick does not reach stays selected for the next one — nothing is dropped by the cap.
    private const int Limit = 50;

    private readonly IPrivacyRequestRepository _repository;

    public GetPrivacyRequestsAwaitingEscalationQueryHandler(IPrivacyRequestRepository repository)
        => _repository = repository;

    public Task<IReadOnlyList<PrivacyRequestAwaitingEscalation>> HandleAsync(
        GetPrivacyRequestsAwaitingEscalationQuery query, CancellationToken cancellationToken)
        => _repository.GetAwaitingEscalationAsync(query.RequestedBefore, Limit, cancellationToken);
}
