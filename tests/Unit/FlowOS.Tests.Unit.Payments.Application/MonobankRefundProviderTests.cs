using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Monobank;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// Records what the provider asked monobank, and answers whatever the case sets up. A hand-written fake
// rather than a substitute: the assertions are about the ARGUMENTS of a money-moving call — which
// reference went out as the invoice id and which as extRef — and reading those back off a recorded call
// is what this class exists to make obvious.
internal sealed class RecordingMonobankApi : IMonobankApiClient
{
    public string? CancelledInvoiceId { get; private set; }
    public string? CancelledExtRef { get; private set; }
    public long CancelledAmount { get; private set; }
    public int CancelCalls { get; private set; }
    public string? StatusQueriedInvoiceId { get; private set; }

    public MonobankCancelResult? CancelAnswer { get; set; }

    public Task<byte[]?> GetReceiptAsync(string invoiceId, string merchantToken, CancellationToken ct)
        => throw new NotSupportedException("This fake covers refunds, not receipts.");
    public MonobankInvoiceStatusResult? StatusAnswer { get; set; }

    public Task<MonobankCancelResult?> CancelInvoiceAsync(
        string invoiceId, string extRef, long amountKopecks, string merchantToken, CancellationToken ct)
    {
        CancelCalls++;
        CancelledInvoiceId = invoiceId;
        CancelledExtRef = extRef;
        CancelledAmount = amountKopecks;
        return Task.FromResult(CancelAnswer);
    }

    public Task<MonobankInvoiceStatusResult?> GetInvoiceStatusAsync(
        string invoiceId, string merchantToken, CancellationToken ct)
    {
        StatusQueriedInvoiceId = invoiceId;
        return Task.FromResult(StatusAnswer);
    }

    public Task<(string InvoiceId, string PageUrl)> CreateInvoiceAsync(
        long amountKopecks, string description, string orderId, string webHookUrl, string redirectUrl,
        string merchantToken, bool saveCard, string? walletId, CancellationToken ct)
        => throw new NotSupportedException("A refund never creates an invoice.");
}

// #5057 — the monobank refund rail. #5054 stopped a monobank charge being refunded through LiqPay by
// refusing the rail outright; these are the cases that make the refusal unnecessary.
//
// The two failures worth naming, because both were invisible in the port that came before: monobank's
// /invoice/cancel takes ITS invoice id (our order reference names nothing it knows), and it reports every
// cancellation of an invoice in one cancelList keyed by the merchant's extRef (so a status query that
// names the charge answers about whichever refund is listed first).
public sealed class MonobankRefundProviderTests
{
    private const string InvoiceId = "p2_9ZgpZVsl3";
    private const string ChargeOrderRef = "order-9c1f";
    private const string AttemptRef = "order-9c1f:refund:6f0a";
    private static readonly ConnectionOwner Payee = ConnectionOwner.Studio(TenantId.New());

    private static (MonobankRefundProvider Provider, RecordingMonobankApi Api) Build()
    {
        var api = new RecordingMonobankApi();
        var credentials = Substitute.For<IPaymentProviderCredentialResolver>();
        credentials.ResolveAsync(Arg.Any<ConnectionOwner>(), PaymentProvider.Monobank, Arg.Any<CancellationToken>())
            .Returns(new ResolvedProviderCredential("x-token", IsPlatformFallback: false));
        return (new MonobankRefundProvider(api, credentials), api);
    }

    // #5070's IsSoleRefundOfEntireCharge is false here on purpose: this rail must never consult it. It
    // correlates by extRef out of cancelList, so its answers below are reached without any help from a
    // ledger inference — a monobank case that only passed with the flag set would be reading the wrong
    // field.
    private static RefundReference Reference(string? providerReference = InvoiceId)
        => new(Payee, ChargeOrderRef, providerReference, AttemptRef, IsSoleRefundOfEntireCharge: false);

    [Fact]
    public void ItClaimsTheMonobankRail()
        => Assert.Equal(PaymentProvider.Monobank, Build().Provider.Provider);

    // The first of the two port mismatches #5057 exists for: the invoice id goes out as the invoice id,
    // and our own order reference — which monobank has never seen — goes nowhere near it.
    [Fact]
    public async Task Refund_CancelsTheInvoice_ByItsInvoiceId_AndCarriesTheAttemptsOwnExtRef()
    {
        var (provider, api) = Build();
        api.CancelAnswer = new MonobankCancelResult("success", "{}");

        var result = await provider.RefundAsync(Reference(), 4200, CancellationToken.None);

        Assert.Equal(InvoiceId, api.CancelledInvoiceId);
        Assert.Equal(AttemptRef, api.CancelledExtRef);
        Assert.NotEqual(ChargeOrderRef, api.CancelledInvoiceId);
        Assert.Equal(4200, api.CancelledAmount);
        Assert.Equal(RefundOutcome.ConfirmedSuccess, result.Outcome);
    }

    [Fact]
    public async Task Refund_WhenMonobankAnswersInsufficientFunds_IsRejectedWithATypedReason()
    {
        var (provider, api) = Build();
        api.CancelAnswer = new MonobankCancelResult("failure", "{}", ErrorCode: "1001");

        var result = await provider.RefundAsync(Reference(), 4200, CancellationToken.None);

        Assert.Equal(RefundOutcome.ConfirmedRejected, result.Outcome);
        Assert.Equal("monobank.cancel_insufficient_funds", result.FailureCode);
    }

    // An inconclusive call is the case DEC-069-A ruling #6 exists for: the cancel may have executed, so
    // guessing "rejected" here is what refunds a client twice.
    [Fact]
    public async Task Refund_WhenTheCallIsInconclusive_IsUnknown_NotRejected()
    {
        var (provider, api) = Build();
        api.CancelAnswer = null;

        var result = await provider.RefundAsync(Reference(), 4200, CancellationToken.None);

        Assert.Equal(RefundOutcome.Unknown, result.Outcome);
    }

    // "processing" is the only status word the Acquiring doc actually prints for a cancellation, and it is
    // explicitly not terminal. An unpublished word must land in the same place — the doc enumerates no
    // vocabulary here, so anything unrecognised waits for the sweep rather than settling the row.
    [Theory]
    [InlineData("processing")]
    [InlineData("some_word_monobank_has_not_published")]
    public async Task Refund_OnANonTerminalOrUnknownWord_IsUnknown(string status)
    {
        var (provider, api) = Build();
        api.CancelAnswer = new MonobankCancelResult(status, "{}");

        var result = await provider.RefundAsync(Reference(), 4200, CancellationToken.None);

        Assert.Equal(RefundOutcome.Unknown, result.Outcome);
    }

    [Fact]
    public async Task Refund_OnFailure_IsConfirmedRejected_WithACode()
    {
        var (provider, api) = Build();
        api.CancelAnswer = new MonobankCancelResult("failure", "{}");

        var result = await provider.RefundAsync(Reference(), 4200, CancellationToken.None);

        Assert.Equal(RefundOutcome.ConfirmedRejected, result.Outcome);
        Assert.False(string.IsNullOrWhiteSpace(result.FailureCode));
    }

    // A charge on the monobank rail with no invoice id cannot be cancelled, and the request provably never
    // left this process — so this is the one "rejected" that is a measurement rather than a guess. It must
    // also not reach the API at all: sending our order reference in the invoice id's place is the very
    // call #5054 stopped.
    [Fact]
    public async Task Refund_WithNoInvoiceReference_IsRejectedWithoutCallingMonobank()
    {
        var (provider, api) = Build();

        var result = await provider.RefundAsync(Reference(providerReference: null), 4200, CancellationToken.None);

        Assert.Equal(RefundOutcome.ConfirmedRejected, result.Outcome);
        Assert.Equal(0, api.CancelCalls);
    }

    // The mirror image, and the asymmetry is the point: here a cancel WAS dispatched (that is why the row
    // is Pending) and we merely cannot ask about it. Rejecting would settle a refund that may have landed.
    [Fact]
    public async Task CheckStatus_WithNoInvoiceReference_IsUnknown_NotRejected()
    {
        var (provider, _) = Build();

        var result = await provider.CheckStatusAsync(Reference(providerReference: null), CancellationToken.None);

        Assert.Equal(RefundOutcome.Unknown, result.Outcome);
    }

    // The second port mismatch. Two refunds against one invoice, listed together, distinguishable only by
    // extRef — and the sibling here is the one that FAILED, so matching the wrong entry would mark a
    // landed refund as rejected and send the host to refund it again by hand.
    [Fact]
    public async Task CheckStatus_MatchesItsOwnCancellation_NotASiblingAgainstTheSameInvoice()
    {
        var (provider, api) = Build();
        api.StatusAnswer = new MonobankInvoiceStatusResult("success", null, "{}",
        [
            new MonobankCancelEntry("failure", "order-9c1f:refund:OTHER"),
            new MonobankCancelEntry("success", AttemptRef),
        ]);

        var result = await provider.CheckStatusAsync(Reference(), CancellationToken.None);

        Assert.Equal(InvoiceId, api.StatusQueriedInvoiceId);
        Assert.Equal(RefundOutcome.ConfirmedSuccess, result.Outcome);
    }

    // The invoice's OWN status says nothing about a refund of it — a fully refunded invoice still reads
    // "success". Without a matching cancelList entry the answer is Unknown, never the invoice's word.
    [Fact]
    public async Task CheckStatus_WithNoMatchingEntry_IsUnknown_EvenWhenTheInvoiceItselfReadsSuccess()
    {
        var (provider, api) = Build();
        api.StatusAnswer = new MonobankInvoiceStatusResult("success", null, "{}",
            [new MonobankCancelEntry("success", "order-9c1f:refund:OTHER")]);

        var result = await provider.CheckStatusAsync(Reference(), CancellationToken.None);

        Assert.Equal(RefundOutcome.Unknown, result.Outcome);
    }

    [Fact]
    public async Task CheckStatus_WhenTheQueryIsInconclusive_IsUnknown()
    {
        var (provider, api) = Build();
        api.StatusAnswer = null;

        var result = await provider.CheckStatusAsync(Reference(), CancellationToken.None);

        Assert.Equal(RefundOutcome.Unknown, result.Outcome);
    }

    // The issue's headline, asserted against the REAL implementation rather than a substitute claiming the
    // rail: with this class registered, a monobank charge resolves to a provider and so can never answer
    // payment.refund_provider_unsupported. PrivatBankTerminal is left as the rail that genuinely has none.
    [Fact]
    public void TheRegistryResolvesTheMonobankRail_AndStillHasNoProviderForPrivatBankTerminal()
    {
        var (provider, _) = Build();
        var registry = new RefundProviderRegistry([provider]);

        Assert.NotNull(registry.For(PaymentProvider.Monobank));
        Assert.Null(registry.For(PaymentProvider.PrivatBankTerminal));
    }
}
