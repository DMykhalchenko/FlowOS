// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Admin;
using FlowOS.Web.Components;
using FlowOS.Web.Security;

namespace FlowOS.Web.Payments;

/// <summary>
/// «80% · 16 з 20 онлайн-оплат · Тариф» (D52-X66c, board <c>ActualProLimit80</c>): one payee of the person whose online payments this month are at 80 % of the limit or past it.
/// <paramref name="Used"/> may be above <paramref name="Limit"/> (a payer with no way to pay on site goes through past it, D52-X66b); <paramref name="Href"/> is the payee's «Тариф».
/// </summary>
public sealed record OnlinePaymentLimitReminder(PaymentsSubject Subject, int Used, int Limit, bool IsReached, string Href)
{
    /// <summary>The number in the ring: the share of the limit, never above 100.</summary>
    public int Percent => Limit <= 0 ? 100 : Math.Min(100, Used * 100 / Limit);
}

/// <summary>Reads the online-payment-limit rows of «Потребує дії» (D52-X66c). The row is read, never stored: it follows the month and Pro by itself.</summary>
public interface IOnlinePaymentLimitReminderClient
{
    /// <summary>The space's row (its host) and the teacher's own, each only from 80 % of its limit. Empty when the flag is off, the payee holds Pro, or nothing could be read.</summary>
    Task<IReadOnlyList<OnlinePaymentLimitReminder>> GetAsync(ClaimsPrincipal user, PlatformActorId actorId, CancellationToken cancellationToken);
}

public sealed class OnlinePaymentLimitReminderClient(
    ActiveFacetRoles facetRoles,
    IPaymentProviderConnectionsClient payments,
    ILogger<OnlinePaymentLimitReminderClient> logger) : IOnlinePaymentLimitReminderClient
{
    public async Task<IReadOnlyList<OnlinePaymentLimitReminder>> GetAsync(ClaimsPrincipal user, PlatformActorId actorId, CancellationToken cancellationToken)
    {
        try
        {
            var reminders = new List<OnlinePaymentLimitReminder>();

            if (TenantOf(user) is { } tenant && await facetRoles.HoldsAsync(user, AppFacet.Host).ConfigureAwait(false)
                && await ReadAsync(PaymentsSubject.Studio(tenant.Value), FlowOS.Web.Components.Shared.Settings.PlanComparisonBody.SpaceRoute, cancellationToken).ConfigureAwait(false) is { } space)
                reminders.Add(space);

            if (await facetRoles.HoldsAsync(user, AppFacet.Teacher).ConfigureAwait(false)
                && await ReadAsync(PaymentsSubject.Practitioner(actorId.Value), FlowOS.Web.Components.Shared.Settings.PlanComparisonBody.PractitionerRoute, cancellationToken).ConfigureAwait(false) is { } teacher)
                reminders.Add(teacher);

            return reminders;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The online-payment limit rows could not be read for actor {ActorId}", actorId.Value);
            return [];
        }
    }

    private async Task<OnlinePaymentLimitReminder?> ReadAsync(PaymentsSubject subject, string href, CancellationToken cancellationToken) =>
        await payments.GetOnlinePaymentQuotaAsync(subject, cancellationToken).ConfigureAwait(false) is { Limit: { } limit } reading && (reading.IsNear || reading.IsReached)
            ? new OnlinePaymentLimitReminder(subject, reading.Used, limit, reading.IsReached, href)
            : null;

    private static TenantId? TenantOf(ClaimsPrincipal user) =>
        (user.FindFirst(FlowClaimTypes.TenantIdSnakeCase)?.Value ?? user.FindFirst(FlowClaimTypes.TenantIdCamelCase)?.Value) is { } raw && Guid.TryParse(raw, out var id) ? new TenantId(id) : null;
}
