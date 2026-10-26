// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Conversion;

namespace FlowOS.Modules.Platform.Application.Conversion;

/// <summary>
/// The operator's lead list for one status — unanswered (the default, still work to do), or the
/// read-only Answered/Dismissed history (#5982). One query, one filter: there is no "all statuses" mode,
/// because a lead is in exactly one of the three states and the page renders exactly one at a time.
/// </summary>
public sealed record GetConversionLeadsByStatusQuery(ConversionLeadStatus Status);

/// <param name="MaskedContact">The contact as the list may show it («••• 54 10», «@k•••a»); null once the lead closed or when
/// it came from the earlier form. The full value is only ever returned by <see cref="RevealConversionLeadContactHandler"/>,
/// which audits it (DEC-323).</param>
/// <param name="ResolvedByActorId">The resolving operator's <c>PlatformActorId</c> (#6022) — a raw id, not a
/// display name; the Web client resolves it to something an operator can read.</param>
public sealed record ConversionLeadQueueItem(
    Guid Id,
    string Name,
    string? Email,
    ConversionLeadRole? Role,
    string City,
    string? Discipline,
    DateTimeOffset SubmittedAtUtc,
    Guid? ResolvedByActorId,
    DateTimeOffset? ResolvedAtUtc,
    ConversionLeadStatus Status,
    string? MaskedContact,
    DateTimeOffset? ScheduleMovedAtUtc);

public sealed class GetConversionLeadsByStatusQueryHandler
{
    // A public form is rare enough that one page, per status, is the whole surface — mirrors the privacy
    // queue's bound, and each of the three status lists is bounded independently (spec → Behaviour).
    public const int Limit = 200;

    private readonly IConversionLeadRepository _repository;

    public GetConversionLeadsByStatusQueryHandler(IConversionLeadRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<ConversionLeadQueueItem>> HandleAsync(
        GetConversionLeadsByStatusQuery query, CancellationToken cancellationToken)
    {
        var leads = await _repository.GetByStatusAsync(query.Status, Limit, cancellationToken).ConfigureAwait(false);

        return [.. leads.Select(ToItem)];
    }

    internal static ConversionLeadQueueItem ToItem(ConversionLead l) => new(
        l.Id.Value, l.SpaceName, l.Email?.Value, l.Role, l.City, l.Discipline, l.SubmittedAtUtc, l.ResolvedBy?.Value, l.ResolvedAtUtc,
        l.Status, l.Contact?.Mask(), l.ScheduleMovedAtUtc);
}
