// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Web.Platform;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Billing;

/// <summary>
/// The platform operator's end of the subscription ledger — read every subscription, grant a discount on
/// one (#4571). Separate from <see cref="ISubscriptionBillingClient"/>, which is a SUBJECT's read of its
/// own subscription: mixing the two on one client would put a PlatformAdmin-only write next to a
/// self-service read, the split <c>PrivacyRequestAdminClient</c> already draws for the same reason.
/// </summary>
public interface ISubscriptionAdminClient
{
    Task<IReadOnlyList<SubscriptionLedgerRow>> ListAsync(CancellationToken cancellationToken);

    Task<SubscriptionDiscountResult> GrantDiscountAsync(
        SubscriptionSubjectKind subjectKind,
        Guid subjectId,
        int percentOff,
        string reason,
        int? validForPeriods,
        CancellationToken cancellationToken);
}

/// <summary>Either the grant landed, or the aggregate's own dot-namespaced key the page localizes.</summary>
public sealed record SubscriptionDiscountResult(bool Success, string? ErrorCode)
{
    public static SubscriptionDiscountResult Ok() => new(true, null);

    public static SubscriptionDiscountResult Fail(string errorCode) => new(false, errorCode);
}

/// <summary>
/// One ledger row: the subscription, plus the label that says WHOSE it is.
/// </summary>
/// <remarks>
/// <see cref="SubjectLabel"/> is null when the subject can no longer be resolved — a deleted studio or
/// account. The page renders its own italic «видалений суб'єкт» for that; the raw <see cref="SubjectId"/>
/// is carried only so the grant can address the row, and is never rendered (page-canon §8).
/// </remarks>
public sealed record SubscriptionLedgerRow(
    SubscriptionSubjectKind SubjectKind,
    Guid SubjectId,
    string? SubjectLabel,
    SubscriptionViewState State,
    DateTimeOffset? TrialEndsAt,
    DateTimeOffset? CurrentPeriodEndsAt,
    DateTimeOffset? CancelledAt,
    int? DiscountPercentOff,
    string? DiscountReason,
    int? DiscountRemainingPeriods)
{
    public bool HasDiscount => DiscountPercentOff is not null;
}

// ADR-0014: every operation resolves what it needs from a FRESH IServiceScopeFactory child scope rather
// than constructor-injecting it, so this page never shares (and races on) the circuit-scoped
// PlatformDbContext with the shell's own gate query — the #2453 hazard.
public sealed class SubscriptionAdminClient : ISubscriptionAdminClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public SubscriptionAdminClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<SubscriptionLedgerRow>> ListAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ListSubscriptionsQueryHandler>();
        var items = await handler.HandleAsync(new ListSubscriptionsQuery(), cancellationToken).ConfigureAwait(false);

        var rows = new List<SubscriptionLedgerRow>(items.Count);
        foreach (var item in items)
        {
            rows.Add(new SubscriptionLedgerRow(
                item.SubjectKind,
                item.SubjectId,
                await ResolveLabelAsync(scope, item.SubjectKind, item.SubjectId, cancellationToken).ConfigureAwait(false),
                MapState(item.Status),
                item.TrialEndsAt,
                item.CurrentPeriodEndsAt,
                item.CancelledAt,
                item.DiscountPercentOff,
                item.DiscountReason,
                item.DiscountRemainingPeriods));
        }

        return rows;
    }

    public async Task<SubscriptionDiscountResult> GrantDiscountAsync(
        SubscriptionSubjectKind subjectKind,
        Guid subjectId,
        int percentOff,
        string reason,
        int? validForPeriods,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GrantSubscriptionDiscountHandler>();
        try
        {
            await handler
                .HandleAsync(
                    new GrantSubscriptionDiscountCommand(
                        new SubscriptionSubject(subjectKind, subjectId), percentOff, reason, validForPeriods),
                    cancellationToken)
                .ConfigureAwait(false);
            return SubscriptionDiscountResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            // platform.subscription.{not_found,invalid_transition,discount_percent_invalid,
            // discount_reason_required,discount_periods_invalid} reach the page as codes it localizes —
            // never as a raw exception message.
            return SubscriptionDiscountResult.Fail(ex.Message);
        }
    }

    // A subject is an opaque (Kind, Guid) by design — it is deliberately not a foreign key into either
    // identity (SubscriptionSubject). A studio's name comes from this module's own Tenant aggregate; a
    // practitioner has no tenant at all, so their address comes from Identity, which only a Web class may
    // read (#3142). Either may be gone: a null label is a state the page renders, not a failure.
    private static async Task<string?> ResolveLabelAsync(
        AsyncServiceScope scope, SubscriptionSubjectKind kind, Guid subjectId, CancellationToken cancellationToken)
    {
        switch (kind)
        {
            case SubscriptionSubjectKind.Studio:
                var tenants = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
                var tenant = await tenants.FindAsync(new TenantId(subjectId), cancellationToken).ConfigureAwait(false);
                return string.IsNullOrWhiteSpace(tenant?.Name) ? null : tenant.Name;

            case SubscriptionSubjectKind.Practitioner:
                var addresses = scope.ServiceProvider.GetRequiredService<IActorAddressResolver>();
                return await addresses.ResolveEmailAsync(new PlatformActorId(subjectId), cancellationToken).ConfigureAwait(false);

            // SubscriptionSubjectKind is append-only: a third subject added later must force a decision
            // here rather than decaying into an unlabelled row that reads as a deleted one.
            default:
                throw new InvalidOperationException($"platform.subscription.unmapped_subject_kind:{kind}");
        }
    }

    // Free is unreachable here by construction — a ledger row IS a Subscription row, and the free product
    // is the ABSENCE of one (Subscription.cs:11). Same fail-loud stance as SubscriptionBillingClient.
    private static SubscriptionViewState MapState(SubscriptionStatus status) => status switch
    {
        SubscriptionStatus.Trialing => SubscriptionViewState.Trialing,
        SubscriptionStatus.Active => SubscriptionViewState.Active,
        SubscriptionStatus.PastDue => SubscriptionViewState.PastDue,
        SubscriptionStatus.Suspended => SubscriptionViewState.Suspended,
        SubscriptionStatus.Cancelled => SubscriptionViewState.Cancelled,
        _ => throw new InvalidOperationException($"platform.subscription.unmapped_status:{status}"),
    };
}
