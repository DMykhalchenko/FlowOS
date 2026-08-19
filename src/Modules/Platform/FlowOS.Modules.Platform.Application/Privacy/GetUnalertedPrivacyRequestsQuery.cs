// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Modules.Platform.Application.Privacy;

/// <summary>
/// Requests still open that the platform administrators have not been told about recently enough (#3915).
/// </summary>
/// <remarks>
/// <para>The arrival alert (#3883) fires once, off the outbox. Three states it cannot cover, all ending
/// with a legal deadline enforced by somebody remembering to open a page: a request that arrived while no
/// account held a platform admin role, a request whose alert was seen and forgotten, and every request
/// created before those consumers shipped. This query is what a periodic sweep reads to find all three,
/// and it needs no backfill migration to do it — a request nobody was ever told about carries a null
/// <see cref="PrivacyRequest.AdministratorsAlertedAtUtc"/>, which is precisely what an untouched old row
/// already has.</para>
///
/// <para><paramref name="AlertedBefore"/> is what keeps the sweep from paging anyone daily: a request
/// alerted after that instant is left alone, so the interval between two reminders about the same request
/// is the caller's, not the tick's.</para>
/// </remarks>
public sealed record GetUnalertedPrivacyRequestsQuery(DateTimeOffset AlertedBefore);

/// <summary>
/// The little a sweep needs to alert about a request: which one, and whose it is.
/// </summary>
public sealed record UnalertedPrivacyRequest(
    PrivacyRequestId Id,
    PrivacyRequestType RequestType,
    DateTimeOffset RequestedAtUtc);

public sealed class GetUnalertedPrivacyRequestsQueryHandler
{
    // A bound, not a page: an open privacy request is rare, and a sweep that tries to alert about
    // thousands of them in one tick is a mail flood rather than a reminder. Whatever it does not reach
    // this tick, it reaches the next one — the rows stay unalerted, which is the whole selection.
    private const int Limit = 50;

    private readonly IPrivacyRequestRepository _repository;

    public GetUnalertedPrivacyRequestsQueryHandler(IPrivacyRequestRepository repository)
        => _repository = repository;

    public Task<IReadOnlyList<UnalertedPrivacyRequest>> HandleAsync(
        GetUnalertedPrivacyRequestsQuery query, CancellationToken cancellationToken)
        => _repository.GetUnalertedAsync(query.AlertedBefore, Limit, cancellationToken);
}
