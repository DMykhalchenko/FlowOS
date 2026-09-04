// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text;
using System.Text.Json;
using System.Web;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.LiqPay;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #5070 — the LiqPay rail asks ONE endpoint two different questions, and the answers had one mapping
// between them. `action=refund` is answered about the refund; `action=status` is answered about the
// CHARGE — LiqPay's status doc (read 2026-09-04) publishes one transaction's fields and no per-refund
// record of any kind, so a charge that succeeded reads `success` whether or not the refund of it ever
// left this process. That word used to mean ConfirmedSuccess on both paths, so the reconciliation sweep
// marked a refund confirmed that nobody was paid, and marked it terminal.
//
// The pair of cases that carries the whole defect is Refund_ vs CheckStatus_ on the SAME word: one
// confirms, one must not. A suite that only asserted the status path would pass just as well against a
// provider that had stopped confirming anything at all.
public sealed class LiqPayRefundProviderTests
{
    private const string ChargeOrderRef = "order-9c1f";
    private const string AttemptRef = "order-9c1f:refund:6f0a";
    private static readonly ConnectionOwner Payee = ConnectionOwner.Studio(TenantId.New());

    private static (LiqPayRefundProvider Provider, CannedHandler Wire) Build(HttpStatusCode status, string body)
    {
        var wire = new CannedHandler(status, body);
        var credentials = Substitute.For<IPaymentProviderCredentialResolver>();
        credentials.ResolveAsync(Arg.Any<ConnectionOwner>(), PaymentProvider.LiqPay, Arg.Any<CancellationToken>())
            .Returns(new ResolvedProviderCredential("private-key", IsPlatformFallback: false, PublicKey: "i000000001"));

        // The REAL signature service, so the request this suite reads back is byte-for-byte the one LiqPay
        // would receive — including the base64 `data` envelope the action and order_id travel inside.
        var provider = new LiqPayRefundProvider(new HttpClient(wire), new LiqPaySignatureService(), credentials);
        return (provider, wire);
    }

    private static RefundReference Reference(bool isSoleRefundOfEntireCharge = true)
        => new(Payee, ChargeOrderRef, ChargeProviderReference: null, AttemptRef, isSoleRefundOfEntireCharge);

    // Decodes what actually went out. LiqPay takes a form post of `data` (base64 JSON) + `signature`, so
    // the action and the order it names are only readable through the envelope.
    private static JsonElement SentPayload(CannedHandler wire)
    {
        var form = HttpUtility.ParseQueryString(wire.LastBody ?? string.Empty);
        var json = Encoding.UTF8.GetString(Convert.FromBase64String(form["data"]!));
        return JsonDocument.Parse(json).RootElement;
    }

    [Fact]
    public void ItClaimsTheLiqPayRail()
        => Assert.Equal(PaymentProvider.LiqPay, Build(HttpStatusCode.OK, "{}").Provider.Provider);

    // The premise of the whole issue, asserted rather than assumed: the status re-query names the CHARGE.
    // There is nothing else it could name — LiqPay accepts no per-attempt reference and publishes no
    // refund id — which is why the word it answers with cannot be read as being about the attempt.
    [Fact]
    public async Task CheckStatus_AsksAboutTheCharge_BecauseLiqPayCanBeAskedAboutNothingElse()
    {
        var (provider, wire) = Build(HttpStatusCode.OK, """{"result":"ok","status":"success"}""");

        await provider.CheckStatusAsync(Reference(), CancellationToken.None);

        var payload = SentPayload(wire);
        Assert.Equal("status", payload.GetProperty("action").GetString());
        Assert.Equal(ChargeOrderRef, payload.GetProperty("order_id").GetString());
        Assert.DoesNotContain(AttemptRef, wire.LastBody);
    }

    // THE REGRESSION. A charge that succeeded and whose refund never reached LiqPay answers `success`,
    // because the charge did succeed. Unknown sends the row back to the next sweep; ConfirmedSuccess —
    // what this used to be — is the one direction that cannot be walked back, since MarkRefundConfirmed
    // and MarkRefunded are both terminal.
    [Fact]
    public async Task CheckStatus_ReadingTheChargesOwnSuccess_IsUnknown_NotAConfirmedRefund()
    {
        var (provider, _) = Build(HttpStatusCode.OK, """{"result":"ok","status":"success"}""");

        var result = await provider.CheckStatusAsync(Reference(), CancellationToken.None);

        Assert.Equal(RefundOutcome.Unknown, result.Outcome);
    }

    // The control for the case above, and the reason it is a mapping fix rather than a provider that
    // stopped answering: on the REFUND call the very same word is the refund's own answer.
    [Fact]
    public async Task Refund_ReadingTheSameWord_Confirms_BecauseItAnswersAboutTheRefund()
    {
        var (provider, _) = Build(HttpStatusCode.OK, """{"result":"ok","status":"success"}""");

        var result = await provider.RefundAsync(Reference(), 10000, CancellationToken.None);

        Assert.Equal(RefundOutcome.ConfirmedSuccess, result.Outcome);
    }

    // `reversed` is LiqPay's "Payment refunded", and it is the one status answer that says money went
    // back. It names this attempt only when nothing else on the charge could account for it.
    [Fact]
    public async Task CheckStatus_ConfirmsAReversal_WhenThisAttemptIsTheOnlyThingItCouldMean()
    {
        var (provider, _) = Build(HttpStatusCode.OK, """{"result":"ok","status":"reversed"}""");

        var result = await provider.CheckStatusAsync(Reference(isSoleRefundOfEntireCharge: true), CancellationToken.None);

        Assert.Equal(RefundOutcome.ConfirmedSuccess, result.Outcome);
    }

    // The other half of the issue: with a second refund on the charge, a charge-level reversal may be the
    // SIBLING's. LiqPay documents no status for a partially reversed charge at all, so there is nothing
    // here to tell the two apart — exactly the ambiguity DEC-069-A ruling #6 forbids guessing at.
    [Fact]
    public async Task CheckStatus_LeavesAReversalUnresolved_WhenAnotherRefundCouldAccountForIt()
    {
        var (provider, _) = Build(HttpStatusCode.OK, """{"result":"ok","status":"reversed"}""");

        var result = await provider.CheckStatusAsync(Reference(isSoleRefundOfEntireCharge: false), CancellationToken.None);

        Assert.Equal(RefundOutcome.Unknown, result.Outcome);
    }

    // The other direction of the same defect, and the one that costs a client money twice. `error` is not
    // only a transaction state on this rail: LiqPay's Errors doc gives the API-refusal envelope as
    // `{"status":"error","err_code":"err_auth",…}`, so a rotated credential or a charge reference LiqPay
    // has never seen arrives wearing the word a declined payment wears. Rejecting on it would settle a
    // refund that may already have landed, free the order's pending-refund slot, and leave the charge
    // RefundOwed — which is a host refunding a second time.
    [Theory]
    [InlineData("""{"status":"error","err_code":"err_auth","err_description":"Authorization is required"}""")]
    [InlineData("""{"status":"error","err_code":"payment_not_found"}""")]
    [InlineData("""{"result":"error","status":"failure","err_code":"payment_err_status"}""")]
    public async Task CheckStatus_NeverRejectsARefund_OnAWordThatMayBeAnApiRefusal(string body)
    {
        var (provider, _) = Build(HttpStatusCode.OK, body);

        var result = await provider.CheckStatusAsync(Reference(), CancellationToken.None);

        Assert.Equal(RefundOutcome.Unknown, result.Outcome);
    }

    // The control for the case above: on the REFUND call the same words DO settle the attempt, because a
    // declined reversal and a refused request agree on the only thing that matters there — no money moved.
    [Fact]
    public async Task Refund_RejectsOnTheSameWords_BecauseNothingMovedEitherWay()
    {
        var (provider, _) = Build(HttpStatusCode.OK, """{"status":"error","err_code":"err_auth"}""");

        var result = await provider.RefundAsync(Reference(), 10000, CancellationToken.None);

        Assert.Equal(RefundOutcome.ConfirmedRejected, result.Outcome);
        Assert.Equal("err_auth", result.FailureCode);
    }

    // `wait_reserve` is evidence the refund request DID reach LiqPay ("funds are reserved to make a refund
    // according to a refund request") and no evidence at all that the money moved. Ask again.
    [Fact]
    public async Task CheckStatus_OnAReserveHeldForTheRefund_IsUnknown()
    {
        var (provider, _) = Build(HttpStatusCode.OK, """{"result":"ok","status":"wait_reserve","wait_reserve_status":"true"}""");

        var result = await provider.CheckStatusAsync(Reference(), CancellationToken.None);

        Assert.Equal(RefundOutcome.Unknown, result.Outcome);
    }

    [Fact]
    public async Task CheckStatus_OnANonSuccessResponse_IsUnknown()
    {
        var (provider, _) = Build(HttpStatusCode.BadGateway, "upstream is down");

        var result = await provider.CheckStatusAsync(Reference(), CancellationToken.None);

        Assert.Equal(RefundOutcome.Unknown, result.Outcome);
    }

    [Fact]
    public async Task CheckStatus_OnAnUnparseableBody_IsUnknown()
    {
        var (provider, _) = Build(HttpStatusCode.OK, "<html>maintenance</html>");

        var result = await provider.CheckStatusAsync(Reference(), CancellationToken.None);

        Assert.Equal(RefundOutcome.Unknown, result.Outcome);
    }

    // The refund call carries the amount LiqPay requires, in hryvnias — the status call carries none, and
    // that asymmetry is what the shared transport has to keep straight now that the two map differently.
    [Fact]
    public async Task Refund_SendsTheAmountInMajorUnits_AndTheStatusCallSendsNone()
    {
        var (provider, wire) = Build(HttpStatusCode.OK, """{"result":"ok","status":"reversed"}""");

        await provider.RefundAsync(Reference(), 4250, CancellationToken.None);
        Assert.Equal("42.50", SentPayload(wire).GetProperty("amount").GetString());

        await provider.CheckStatusAsync(Reference(), CancellationToken.None);
        Assert.False(SentPayload(wire).TryGetProperty("amount", out _));
    }
}
