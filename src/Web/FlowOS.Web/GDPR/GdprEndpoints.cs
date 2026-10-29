// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Web.Admin;
using FlowOS.Web.Payments;

namespace FlowOS.Web.GDPR;

internal static class GdprEndpoints
{
    internal static IEndpointRouteBuilder MapGdprEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/admin/gdpr").RequireAuthorization(TenantIntegrationAdminEndpoints.PolicyName);

        // ERASURE CROSSES THE MODULES, OR IT IS NOT ERASURE (#2369).
        //
        // This used to erase a CLIENT — name, email, phone, platform link, all in CRM — and leave the
        // person's STORED CARD TOKEN sitting in Payments, because nothing crossed the boundary. The
        // erasure-status endpoint below then answered `isErased: true`, so the system said "forgotten"
        // while still holding the means to charge them. That is not a missing feature; it is an untruth in
        // an audit trail.
        //
        // Web is the composition root and the one place the two modules may meet (#1904), so the fan-out
        // lives here. CRM decides what "erased" means for a person; Payments decides what it means for a
        // token; neither reaches into the other.
        group.MapPost("/erase/{clientId:guid}", async (
            Guid clientId,
            ClaimsPrincipal user,
            EraseClientDataHandler handler,
            EraseStoredPaymentTokensHandler paymentTokens,
            ErasePaymentRecordsForClientHandler paymentRecords,
            IPaymentPayerResolver payerResolver,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            // #4638 — resolved through the same policy the write side used: a client linked to a platform
            // actor has its stored methods saved under the ACTOR-kind PaymentClientId, so erasing by the
            // raw CRM id would silently miss them and the erasure-status endpoint would keep answering
            // "erased" over a token that still works.
            //
            // #9009 — and resolved BEFORE the CRM erase: Client.Erase() clears LinkedActorId, so asked
            // afterwards the resolver answers the CRM-kind id and both Payments handlers look under an id
            // nothing was billed under. A retry cannot recover it either, the link being gone for good.
            var paymentClientId = await payerResolver.ResolveFromCrmClientAsync(tenantId, clientId, ct);

            var dto = await handler.HandleAsync(new EraseClientDataCommand(tenantId, new ClientId(clientId)), ct);

            // The tokens go after the client, not before: if the CRM erase refuses (no such client), there
            // is nothing to erase in Payments either, and we must not scrub a token on the strength of a
            // request that was about to fail.
            var tokensErased = await paymentTokens.HandleAsync(
                new EraseStoredPaymentTokensCommand(tenantId, paymentClientId), ct);

            // #8697 — then the ledger: the client's orders and settlements are anonymised in place (the
            // amounts stay, the person goes), after the token so a card that can still charge is never left
            // behind a ledger that already forgot whose it is.
            var records = await paymentRecords.HandleAsync(
                new ErasePaymentRecordsForClientCommand(tenantId, paymentClientId), ct);

            return Results.Ok(new
            {
                client = dto,
                paymentTokensErased = tokensErased,
                paymentOrdersErased = records.OrdersErased,
                paymentsErased = records.PaymentsErased,
            });
        });

        group.MapGet("/erasure-status/{clientId:guid}", async (
            Guid clientId,
            ClaimsPrincipal user,
            GetClientQueryHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var client = await handler.HandleAsync(new GetClientQuery(tenantId, new ClientId(clientId)), ct);
            if (client is null)
                return Results.NotFound();

            return Results.Ok(new { clientId, isErased = client.IsErased });
        });

        return app;
    }
}
