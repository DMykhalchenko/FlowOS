// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Admin;
using FlowOS.Web.Components;
using FlowOS.Web.Localization;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using Microsoft.Net.Http.Headers;

namespace FlowOS.Web.Payments;

// #11064 (D52-X1) — «Відкрити чек»: monobank's receipt of one payment, streamed to the person allowed to see it and never stored. Behind Release.Payments.ProviderReceipt.
internal static class PaymentReceiptEndpoints
{
    internal static string PathOf(Guid tenantId, Guid paymentId) => $"/payments/receipt/{tenantId}/{paymentId}";

    internal static IEndpointRouteBuilder MapPaymentReceiptEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/payments/receipt/{tenantId:guid}/{paymentId:guid}", async (
            Guid tenantId,
            Guid paymentId,
            ClaimsPrincipal user,
            HttpContext http,
            IReleaseFlagGate releases,
            IAuthorizationService authorization,
            IClientRepository clients,
            GetPaymentReceiptQueryHandler handler,
            IStringLocalizer<SharedResource> localizer,
            CancellationToken ct) =>
        {
            if (!releases.IsEnabled(ReleaseFlags.PaymentsProviderReceipt)
                || !Guid.TryParse(user.FindFirst(FlowClaimTypes.PlatformActorId)?.Value, out var actor))
                return Results.NotFound();

            var person = new PlatformActorId(actor);
            var space = new TenantId(tenantId);
            var own = await clients.GetByLinkedActorAcrossTenantsAsync(person, ct);
            TenantId? staffOf = TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var claimed)
                && (await authorization.AuthorizeAsync(user, AuthorizationPolicies.StudioStaff)).Succeeded
                    ? claimed
                    : null;

            var receipt = await handler.HandleAsync(
                new GetPaymentReceiptQuery(space, new PaymentId(paymentId), new PaymentReceiptViewer(
                    person, own.Where(c => c.TenantId == space).Select(c => c.Id.Value).ToList(), staffOf)),
                ct);

            http.Response.Headers[HeaderNames.CacheControl] = "private, no-store";
            return receipt.Outcome switch
            {
                PaymentReceiptOutcome.Found => Results.File(receipt.Pdf!, "application/pdf", "receipt.pdf"),
                // A body keeps the status-code pages away: the person reads why the tab has no receipt.
                PaymentReceiptOutcome.NotReady => Results.Text(localizer["Payment.ReceiptNotReady"].Value, "text/plain; charset=utf-8", statusCode: StatusCodes.Status404NotFound),
                _ => Results.NotFound(),
            };
        })
        .RequireAuthorization()
        .RequireRateLimiting("payment-receipt");

        return app;
    }
}
