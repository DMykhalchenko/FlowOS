// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Admin;
using FlowOS.Web.Components;
using FlowOS.Web.Security;

namespace FlowOS.Web.Payments;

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
