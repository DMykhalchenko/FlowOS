// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Web.Components;
using FlowOS.Web.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Billing;

public sealed class ProCardMissingRowClient(
    ActiveFacetRoles facetRoles,
    IServiceScopeFactory scopeFactory,
    ILogger<ProCardMissingRowClient> logger) : IProCardMissingRowClient
{
    public async Task<ProCardMissingRow?> GetAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        try
        {
            var raw = user.FindFirst(FlowClaimTypes.TenantIdSnakeCase)?.Value ?? user.FindFirst(FlowClaimTypes.TenantIdCamelCase)?.Value;
            if (!Guid.TryParse(raw, out var tenant) || !await facetRoles.HoldsAsync(user, AppFacet.Host).ConfigureAwait(false))
                return null;

            await using var scope = scopeFactory.CreateAsyncScope();
            var endsAt = await scope.ServiceProvider.GetRequiredService<GetCardlessProEndHandler>()
                .HandleAsync(new GetCardlessProEndQuery(SubscriptionSubject.Studio(new TenantId(tenant))), cancellationToken)
                .ConfigureAwait(false);
            return endsAt is { } at ? new ProCardMissingRow(at, SubscriptionSubjectNotificationHandler.StudioRoute) : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The card-missing row could not be read");
            return null;
        }
    }
}
