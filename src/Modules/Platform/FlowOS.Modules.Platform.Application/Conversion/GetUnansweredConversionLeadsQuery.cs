// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Conversion;

namespace FlowOS.Modules.Platform.Application.Conversion;

/// <summary>
/// The operator's queue of leads nobody has answered yet (#4076).
/// </summary>
public sealed record GetUnansweredConversionLeadsQuery;

public sealed record ConversionLeadQueueItem(
    Guid Id,
    string Name,
    string Email,
    string City,
    string? Discipline,
    DateTimeOffset SubmittedAtUtc);

public sealed class GetUnansweredConversionLeadsQueryHandler
{
    // A public form is rare enough that one page is the whole surface, same bound as the privacy queue.
    private const int Limit = 200;

    private readonly IConversionLeadRepository _repository;

    public GetUnansweredConversionLeadsQueryHandler(IConversionLeadRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<ConversionLeadQueueItem>> HandleAsync(
        GetUnansweredConversionLeadsQuery query, CancellationToken cancellationToken)
    {
        var leads = await _repository.GetUnansweredAsync(Limit, cancellationToken).ConfigureAwait(false);

        return [.. leads.Select(l => new ConversionLeadQueueItem(
            l.Id.Value, l.Name, l.Email.Value, l.City, l.Discipline, l.SubmittedAtUtc))];
    }
}
