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

    // #5057 — LiqPay reads ONE field off the reference and ignores the rest. Its v3 API keys a refund on
    // `order_id`, our own reference for the charge: there is no separate provider-side handle to pass
    // (ChargeProviderReference), and it accepts no per-attempt merchant reference of its own (AttemptRef).
    // For the REFUND call that is a fair shape — the charge is what a reversal names. The STATUS call
    // needs a second field, and #5070 below is why: the same reference identifies the charge there too,
    // which is exactly the problem.
    public async Task<RefundResult> RefundAsync(RefundReference reference, long amountKopecks, CancellationToken cancellationToken)
    {
        var status = await CallAsync(reference.Payee, reference.ChargeOrderRef, "refund", amountKopecks, cancellationToken)
            .ConfigureAwait(false);

        // This response is the REFUND request's own answer, so its vocabulary is about the refund:
        // `reversed` is the documented success (LiqPay's refund doc, read 2026-09-04, whose sample
        // response is exactly `{"result":"ok","status":"reversed"}`), and `success` alongside it.
        return status.Word switch
        {
            "success" or "reversed" => new RefundResult(RefundOutcome.ConfirmedSuccess),

            // Rejected covers BOTH things this word can be — a declined reversal and an API refusal
            // (`err_auth`, `invalid_signature`, a disconnected merchant; LiqPay's Errors doc gives that
            // envelope as `{"status":"error","err_code":…}`) — because on the refund call they agree on the
            // only thing that matters: no money moved. That is why the status path above cannot reuse this
            // arm, where the same word would settle a refund that may already have landed.
            "error" or "failure" => new RefundResult(RefundOutcome.ConfirmedRejected, status.ErrorCode ?? "liqpay_error"),
            // "processing" / "wait_reserve" / anything else unrecognised — genuinely not resolved yet,
            // never guessed into success or failure (ruling #6).
            _ => new RefundResult(RefundOutcome.Unknown),
        };
    }

    // #5070 — THE SAME CALL SHAPE, A DIFFERENT QUESTION, and reading one answer as the other is what this
    // method exists to stop. `action=status` takes the CHARGE's order_id, and LiqPay's status doc (read
    // 2026-09-04) publishes one transaction's fields: there is no refund list, no per-refund entry, no
    // field naming a reversal — nothing this rail can correlate to an attempt the way monobank's
    // `cancelList` extRef is correlated. So the charge's own `success` says the CHARGE succeeded, which it
    // did; mapping it to ConfirmedSuccess (as the shared mapping used to) marked a refund confirmed that
    // nobody was ever paid, and marked it terminal, so nothing retried.
    //
    // What survives is `reversed` — "Payment refunded" in that same doc — and it is trustworthy only where
    // it cannot mean a DIFFERENT refund: IsSoleRefundOfEntireCharge, computed off our ledger by the caller.
    // Note which direction the doubt runs: LiqPay documents no status for a partially reversed charge at
    // all, so a `reversed` on a charge carrying a second refund is precisely the ambiguity ruling #6
    // forbids guessing at.
    public async Task<RefundResult> CheckStatusAsync(RefundReference reference, CancellationToken cancellationToken)
    {
        var status = await CallAsync(reference.Payee, reference.ChargeOrderRef, "status", amountKopecks: null, cancellationToken)
            .ConfigureAwait(false);

        return status.Word switch
        {
            "reversed" when reference.IsSoleRefundOfEntireCharge => new RefundResult(RefundOutcome.ConfirmedSuccess),

            // EVERY OTHER ANSWER IS UNKNOWN, `error` and `failure` included, and that is the second half
            // of #5070 rather than an excess of caution. Those two are not only transaction states here:
            // LiqPay's Errors doc (read 2026-09-04) gives the API-refusal envelope as
            // `{"status":"error","err_code":"err_auth",…}` and says it is sent "when status of a request is
            // failure or error" — so `payment_not_found`, `invalid_signature`, `err_access` and a
            // disconnected merchant all arrive wearing the same word as a declined payment. On the REFUND
            // call that ambiguity is harmless (nothing moved either way, so ConfirmedRejected is true of
            // both); HERE it would mark a refund that may well have landed as refused, and the sweep's own
            // #4544 comment names this exact hazard — asking the wrong account "returns 'no such
            // transaction', which reads exactly like a rejected refund". A charge-level status re-query
            // therefore never REJECTS a refund on this rail; it can only confirm one, and only above.
            //
            // `success` is the charge's own (the defect this method exists for), an unattributable
            // `reversed` is a sibling refund's, and `wait_reserve` is worth naming for the opposite reason:
            // it means LiqPay HAS the refund request and has reserved the funds — evidence the call landed,
            // but not that the money moved. All of them are the same answer: ask again, and let
            // ReconcileStuckRefundsHandler's warning carry the row to a human if asking stops helping.
            _ => new RefundResult(RefundOutcome.Unknown),
        };
    }

    // The transport half, shared by both actions because the request IS the same shape; what the answer
    // means is not, and that lives in the two callers above.
    private async Task<LiqPayStatusResponse> CallAsync(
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
            // request, so this is Unknown, never ConfirmedRejected. An unrecognised word is how that
            // reaches both callers, and neither of them resolves one.
            return LiqPayStatusResponse.NoAnswer;
        }

        if (!response.IsSuccessStatusCode)
            return LiqPayStatusResponse.NoAnswer;

        JsonElement root;
        try
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            using var document = JsonDocument.Parse(body);
            root = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            // An unparseable response is exactly as informative as no response — Unknown, not rejected.
            return LiqPayStatusResponse.NoAnswer;
        }

        return new LiqPayStatusResponse(
            root.TryGetProperty("status", out var statusProp) ? statusProp.GetString() : null,
            root.TryGetProperty("err_code", out var err) ? err.GetString() : null);
    }

    // LiqPay's answer before it is read as anything: the raw `status` word and, when it carries one, the
    // error code. A null Word is "no answer at all" (timeout, non-2xx, unparseable body) and is the same
    // unresolved case as a word neither caller recognises — which is why one type covers both.
    private readonly record struct LiqPayStatusResponse(string? Word, string? ErrorCode)
    {
        public static LiqPayStatusResponse NoAnswer => new(null, null);
    }
}
