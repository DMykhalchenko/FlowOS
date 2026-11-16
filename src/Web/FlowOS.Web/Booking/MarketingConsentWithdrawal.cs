// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using Microsoft.AspNetCore.DataProtection;

namespace FlowOS.Web.Booking;

/// <summary>
/// DEC-281 item 2 (D28-B2, K4) — the link in a space's news message that takes «Новини простору» back. A person without an account has no actor, so the link names the client row itself, sealed by
/// the data-protection key ring: it cannot be forged or edited, works with no session, and carries no expiry (a message is read months later; withdrawing consent must never lapse).
/// </summary>
public static class MarketingConsentWithdrawalLink
{
    private const string Purpose = "FlowOS.Marketing.Withdrawal";

    private sealed record Payload(Guid TenantId, Guid ClientId);

    public static string Path(IDataProtectionProvider provider, TenantId tenantId, ClientId clientId) =>
        "/public/marketing/withdraw/" + WebUtility.UrlEncode(
            provider.CreateProtector(Purpose).Protect(JsonSerializer.Serialize(new Payload(tenantId.Value, clientId.Value))));

    // Null for anything this server did not seal — tampering, a truncated link, a blob from before a key rotation.
    public static (TenantId Tenant, ClientId Client)? TryRead(IDataProtectionProvider provider, string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
            return null;

        try
        {
            var payload = JsonSerializer.Deserialize<Payload>(provider.CreateProtector(Purpose).Unprotect(token));
            return payload is null ? null : (new TenantId(payload.TenantId), new ClientId(payload.ClientId));
        }
        catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or JsonException or FormatException)
        {
            return null;
        }
    }
}

public static class MarketingConsentWithdrawalEndpoints
{
    public static WebApplication MapMarketingConsentWithdrawalEndpoints(this WebApplication app)
    {
        // GET on purpose: a link in a message is opened, not posted. A link scanner that fetches it withdraws a consent, which is the safe direction.
        app.MapGet("/public/marketing/withdraw/{token}", async (
                string token, IDataProtectionProvider protection, WithdrawMarketingConsentHandler withdraw, CancellationToken ct) =>
            {
                if (MarketingConsentWithdrawalLink.TryRead(protection, token) is { } target)
                    await withdraw.HandleAsync(new WithdrawMarketingConsentCommand(target.Tenant, target.Client), ct);

                // The same page for a valid link, a second click, a client that is gone and a link that was never ours: nothing tells anyone who is on a list.
                return Results.Content(Page, "text/html; charset=utf-8");
            })
            .AllowAnonymous()
            .RequireRateLimiting("anonymous");

        return app;
    }

    // The board MarketingWithdrawn (#7495), 390 wide column.
    private const string Page = """
        <!doctype html><html lang="uk"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><meta name="robots" content="noindex">
        <title>Новини простору · готово</title>
        <link href="https://fonts.googleapis.com/css2?family=Cormorant+Garamond:wght@600&family=Golos+Text:wght@400;500&display=swap" rel="stylesheet">
        <style>
        body{margin:0;background:#f4ecdd;font-family:'Golos Text',system-ui,sans-serif;color:#2a2620}
        .page{min-height:100vh;box-sizing:border-box;padding:96px 24px 24px;background:linear-gradient(180deg,#f4ecdd,#e9dcc2)}
        .in{max-width:390px;margin:0 auto}
        .mark{font-family:'Cormorant Garamond',serif;font-weight:600;font-size:28px;letter-spacing:.02em}
        h1{font-family:'Cormorant Garamond',serif;font-weight:600;font-size:34px;line-height:1.1;margin:56px 0 12px}
        p{font-size:16px;line-height:1.45;color:#5a5144;margin:0 0 10px}
        .rule{border-top:1px solid rgba(42,38,32,.13);margin:24px 0}
        a{display:flex;align-items:center;min-height:44px;font-size:15px;font-weight:500;color:#2a2620;text-decoration:none}
        </style></head>
        <body><div class="page"><div class="in"><div class="mark">FlowOS</div><h1>Готово</h1>
        <p>Ви більше не отримуватимете новин простору.</p><p>Повідомлення про ваші записи приходитимуть, як і раніше.</p>
        <div class="rule"></div><a href="/">На сторінку FlowOS ›</a></div></div></body></html>
        """;
}
