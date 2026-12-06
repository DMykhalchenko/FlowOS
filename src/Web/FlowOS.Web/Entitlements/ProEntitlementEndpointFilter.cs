// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Web.Admin;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Entitlements;

// The Pro-entitlement gate for a TENANT-scoped endpoint group (#3181 Shop, #3182 Gamification): the FIRST
// thing the request meets, before any handler runs. Attach with `.AddEndpointFilter<ProEntitlementEndpointFilter>()`
// on a `MapGroup(...).RequireAuthorization()` whose endpoints are a studio's (Shop's catalogue/orders,
// Gamification's config) — a non-Pro studio gets 403 and never reaches the handler, so this is the real
// security boundary; the feed-cell absence and the admin-page redirect are UX on top of it.
//
// #4901 — a studio that fails this check has never chosen Pro, but it may also never have had a chance to:
// the trial starts with an ACT, not with registration. Before refusing, ask IProTrialGrantService to grant
// one; it is idempotent (GrandfatherProTrialHandler skips a subject that already holds ANY subscription, so
// a studio whose trial already lapsed gets nothing here — same rule as the entitlement check itself).
//
// IProEntitlementQuery/IProTrialGrantService are Scoped, so both are resolved from the request's own service
// provider per call, not constructor-injected (the filter instance outlives a scope). Shared, not
// per-module, so the two gates are provably identical rather than two copies that can drift.
public sealed class ProEntitlementEndpointFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;

        // No tenant on the caller → this surface is not theirs at all; keep the existing "tenant required"
        // contract the handlers already return rather than masking it as a Pro problem.
        if (!TenantIntegrationAdminEndpoints.TryGetTenantId(http.User, out var tenantId))
            return Results.BadRequest(new { error = "tenant.context_required" });

        // D52-X66 / D52-X66c (3), #12216 — with Release.Platform.ProLimits on there is no Pro block and no trial started from here: a trial begins only when the
        // person presses «Спробувати Pro» on «Тариф». The shop's own limit (3 products) comes with the shop layer, so until then the request goes through.
        if (http.RequestServices.GetRequiredService<IReleaseFlagGate>().IsEnabled(ReleaseFlags.PlatformProLimits))
            return await next(context).ConfigureAwait(false);

        var entitlements = http.RequestServices.GetRequiredService<IProEntitlementQuery>();
        if (!await entitlements.IsProAsync(tenantId, http.RequestAborted).ConfigureAwait(false))
        {
            var trials = http.RequestServices.GetRequiredService<IProTrialGrantService>();
            if (!await trials.EnsureTrialAsync(tenantId, http.RequestAborted).ConfigureAwait(false))
                return Results.Json(new { error = DomainErrorCodes.Platform.ProRequired }, statusCode: StatusCodes.Status403Forbidden);
        }

        return await next(context).ConfigureAwait(false);
    }
}
