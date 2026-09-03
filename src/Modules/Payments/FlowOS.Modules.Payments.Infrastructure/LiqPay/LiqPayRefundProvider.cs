// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using System.Globalization;
using System.Text.Json;

namespace FlowOS.Modules.Payments.Infrastructure.LiqPay;

// DEC-069-A (#3419) ruling #3 — v1 ships LiqPay only. The FIRST server-to-server LiqPay call in this
// codebase: checkout (GenerateLiqPayCheckoutHandler) is entirely client-redirect, so no HTTP client to
// LiqPay's own API existed before this. Reuses ILiqPaySignatureService exactly as checkout does — LiqPay's
// v3 API signs every request (checkout, refund, status) the same way.
public sealed class LiqPayRefundProvider : IRefundProvider
{
    private const string RequestUrl = "https://www.liqpay.ua/api/request";

    private readonly HttpClient _http;
    private readonly ILiqPaySignatureService _signature;
    private readonly IPaymentProviderCredentialResolver _credentialResolver;

    public LiqPayRefundProvider(
        HttpClient http, ILiqPaySignatureService signature, IPaymentProviderCredentialResolver credentialResolver)
    {
        _http = http;
        _signature = signature;
        _credentialResolver = credentialResolver;
    }

    public PaymentProvider Provider => PaymentProvider.LiqPay;

    public Task<RefundResult> RefundAsync(ConnectionOwner payee, string providerOrderRef, long amountKopecks, CancellationToken cancellationToken)
        => CallAsync(payee, providerOrderRef, "refund", amountKopecks, cancellationToken);

    public Task<RefundResult> CheckStatusAsync(ConnectionOwner payee, string providerOrderRef, CancellationToken cancellationToken)
        => CallAsync(payee, providerOrderRef, "status", amountKopecks: null, cancellationToken);

    private async Task<RefundResult> CallAsync(
        ConnectionOwner payee, string providerOrderRef, string action, long? amountKopecks, CancellationToken cancellationToken)
    {
        // #4544 — a refund goes back through the rail that took the money, so this resolves the very party
        // the charge path did: the order's payee (DEC-094 rule 1), no longer the venue by default. The two
        // must move together — refunding through a different connection than the one charged fails at the
        // provider, and where it did not fail it would be someone else's money.
        var credential = await _credentialResolver.ResolveAsync(payee, PaymentProvider.LiqPay, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(credential.PublicKey))
            throw new InvalidOperationException("payment.liqpay_public_key_missing");

        // Amount in LiqPay is in major currency units (hryvnias), matching the checkout payload; a status
        // check carries no amount at all, so it is null and EncodeData's WhenWritingNull drops the field.
        var amountField = amountKopecks is { } amount
            ? (amount / 100m).ToString("F2", CultureInfo.InvariantCulture)
            : null;

        var payload = new
        {
            version = 3,
            public_key = credential.PublicKey,
            action,
            order_id = providerOrderRef,
            amount = amountField,
        };

        var data = _signature.EncodeData(payload);
        var sig = _signature.ComputeSignature(data, credential.PlaintextCredential);

        using var content = new FormUrlEncodedContent(new Dictionary<string, string> { ["data"] = data, ["signature"] = sig });

        HttpResponseMessage response;
        try
        {
            response = await _http.PostAsync(RequestUrl, content, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            // Ruling #6 — a transport failure (timeout, DNS, connection reset) is exactly the case the
            // three-valued outcome exists for: we genuinely do not know whether LiqPay received the
            // request, so this is Unknown, never ConfirmedRejected.
            return new RefundResult(RefundOutcome.Unknown);
        }

        if (!response.IsSuccessStatusCode)
            return new RefundResult(RefundOutcome.Unknown);

        JsonElement root;
        try
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            root = JsonDocument.Parse(body).RootElement;
        }
        catch (JsonException)
        {
            // An unparseable response is exactly as informative as no response — Unknown, not rejected.
            return new RefundResult(RefundOutcome.Unknown);
        }

        var status = root.TryGetProperty("status", out var statusProp) ? statusProp.GetString() : null;

        return status switch
        {
            // "success" (status query on an already-settled charge/refund) and "reversed" (a refund that
            // has landed) are LiqPay's own vocabulary for a confirmed outcome.
            "success" or "reversed" => new RefundResult(RefundOutcome.ConfirmedSuccess),
            "error" or "failure" => new RefundResult(
                RefundOutcome.ConfirmedRejected,
                root.TryGetProperty("err_code", out var err) ? err.GetString() : "liqpay_error"),
            // "processing" / "refund_in_progress" / anything else unrecognised — genuinely not resolved
            // yet, never guessed into success or failure.
            _ => new RefundResult(RefundOutcome.Unknown),
        };
    }
}
