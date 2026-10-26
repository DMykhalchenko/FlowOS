// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Conversion;

namespace FlowOS.Modules.Platform.Application.Conversion;

/// <summary>
/// The leads of one board chip (DEC-323, <c>PlatformLeads</c>): «Нові» is Unanswered, «У роботі» is Answered and BookingShown,
/// «Створено» is SpaceCreated, «Не зараз» is Dismissed. A chip is a set of statuses, which the one-status
/// <see cref="GetConversionLeadsByStatusQuery"/> cannot say.
/// </summary>
public sealed record GetConversionLeadsInStatesQuery(IReadOnlyCollection<ConversionLeadStatus> Statuses);

public sealed class GetConversionLeadsInStatesQueryHandler
{
    private readonly IConversionLeadRepository _repository;

    public GetConversionLeadsInStatesQueryHandler(IConversionLeadRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<ConversionLeadQueueItem>> HandleAsync(
        GetConversionLeadsInStatesQuery query, CancellationToken cancellationToken)
    {
        var leads = await _repository
            .GetByStatusesAsync(query.Statuses, GetConversionLeadsByStatusQueryHandler.Limit, cancellationToken)
            .ConfigureAwait(false);

        return [.. leads.Select(GetConversionLeadsByStatusQueryHandler.ToItem)];
    }
}
