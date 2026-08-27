// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Subscriptions;

/// <summary>
/// The platform operator's ledger of every subscription and the discount on it (#4571).
/// </summary>
/// <remarks>
/// The read half of the comp surface: <see cref="Billing.GrantSubscriptionDiscountHandler"/> writes a
/// discount, this says which subjects already carry one. Deliberately NOT filtered to discounted rows —
/// an operator grants a comp to a subject that does not have one yet, so the ledger has to show both.
/// The subject stays an opaque (Kind, Id) here: resolving it to a studio name or a practitioner's address
/// needs Identity, which only the Web layer may read (#3142).
/// </remarks>
public sealed record ListSubscriptionsQuery;

public sealed record SubscriptionLedgerItem(
    SubscriptionSubjectKind SubjectKind,
    Guid SubjectId,
    SubscriptionStatus Status,
    DateTimeOffset? TrialEndsAt,
    DateTimeOffset? CurrentPeriodEndsAt,
    DateTimeOffset? CancelledAt,
    int? DiscountPercentOff,
    string? DiscountReason,
    int? DiscountRemainingPeriods);

public sealed class ListSubscriptionsQueryHandler
{
    // FlowOS sells one paid tier (DEC-093) to a subject count that is small by construction; when it is
    // not, this bound is where pagination gets added. Same bound as the two sibling operator queues.
    private const int Limit = 200;

    private readonly ISubscriptionRepository _subscriptions;

    public ListSubscriptionsQueryHandler(ISubscriptionRepository subscriptions) => _subscriptions = subscriptions;

    public async Task<IReadOnlyList<SubscriptionLedgerItem>> HandleAsync(
        ListSubscriptionsQuery query, CancellationToken cancellationToken)
    {
        var subscriptions = await _subscriptions.ListAllAsync(Limit, cancellationToken).ConfigureAwait(false);

        return [.. subscriptions.Select(s => new SubscriptionLedgerItem(
            s.Subject.Kind,
            s.Subject.Id,
            s.Status,
            s.TrialEndsAt,
            s.CurrentPeriodEndsAt,
            s.CancelledAt,
            s.Discount?.PercentOff,
            s.Discount?.Reason,
            s.Discount?.RemainingPeriods))];
    }
}
