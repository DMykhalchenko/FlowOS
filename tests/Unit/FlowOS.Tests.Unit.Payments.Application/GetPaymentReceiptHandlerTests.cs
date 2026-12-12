// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #11064 — who may read the monobank receipt of a payment, and which payments have one.
public sealed class GetPaymentReceiptHandlerTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("11110000-1111-1111-1111-111111111111"));
    private static readonly Guid CrmClient = Guid.Parse("22220000-2222-2222-2222-222222222222");
    private static readonly PlatformActorId Payer = new(Guid.Parse("33330000-3333-3333-3333-333333333333"));
    private static readonly PlatformActorId Teacher = new(Guid.Parse("44440000-4444-4444-4444-444444444444"));
    private static readonly PlatformActorId Stranger = new(Guid.Parse("55550000-5555-5555-5555-555555555555"));
    private static readonly byte[] Pdf = [0x25, 0x50, 0x44, 0x46];
    private static readonly DateTimeOffset Now = new(2030, 1, 15, 12, 0, 0, TimeSpan.Zero);
    private const string Subject = "receipt-booking";

    private readonly SeedablePaymentRepository _payments = new();
    private readonly SeedableOrderRepository _orders = new();
    private readonly ReceiptMonobankApi _api = new() { Pdf = Pdf };

    private async Task<Payment> ChargeAsync(ConnectionOwner? payee = null, bool settled = true)
    {
        if (payee is { } owner)
            await _orders.AddAsync(Order.Create(Tenant, owner, PaymentClientId.ForCrmClient(CrmClient), Subject, 10000, "Class", Now), CancellationToken.None);

        await new CreateMonobankInvoiceHandler(
                _payments, new OrderProvisioner(_orders), new FakeMonobankApiClient(),
                new ResumeCredentialResolver(), new OnlineCheckoutConnectionRepository(), new ResumeAlwaysProEntitlement())
            .HandleAsync(
                new CreateMonobankInvoiceCommand(Tenant, PaymentClientId.ForCrmClient(CrmClient), Subject, 10000, "Class", "https://x/hook", "https://x/back"),
                CancellationToken.None);

        var order = await _orders.FindBySubjectRefAsync(Tenant, Subject, CancellationToken.None);
        var payment = (await _payments.GetByOrderAsync(order!.Id, Tenant, CancellationToken.None)).Single();
        if (settled)
            payment.MarkCompleted("mono-txn", Now);
        return payment;
    }

    private Task<PaymentReceiptResult> AskAsync(
        Payment payment, PlatformActorId person, Guid[]? clients = null, TenantId? staffOf = null, IPaymentProviderCredentialResolver? credentials = null) =>
        new GetPaymentReceiptQueryHandler(_payments, _orders, credentials ?? new ResumeCredentialResolver(), _api)
            .HandleAsync(new GetPaymentReceiptQuery(Tenant, payment.Id, new PaymentReceiptViewer(person, clients ?? [], staffOf)), CancellationToken.None);

    [Fact]
    public async Task ThePayer_ByTheirClientRecord_GetsThePdf_OfThatInvoice()
    {
        var payment = await ChargeAsync();

        var result = await AskAsync(payment, Payer, clients: [CrmClient]);

        Assert.Equal(PaymentReceiptOutcome.Found, result.Outcome);
        Assert.Equal(Pdf, result.Pdf);
        Assert.Equal(payment.MonobankInvoiceId!.Value.Value, _api.AskedInvoiceId);
    }

    [Fact]
    public async Task AHostOfThePayeeStudio_GetsIt_AndNobodyElseDoes()
    {
        var payment = await ChargeAsync();

        Assert.Equal(PaymentReceiptOutcome.Found, (await AskAsync(payment, Stranger, staffOf: Tenant)).Outcome);
        Assert.Equal(PaymentReceiptOutcome.NotFound, (await AskAsync(payment, Stranger)).Outcome);
        Assert.Equal(PaymentReceiptOutcome.NotFound, (await AskAsync(payment, Stranger, staffOf: new TenantId(Guid.NewGuid()))).Outcome);
    }

    // INV-PAY-040 — a renter's class in a studio's hall carries the studio's tenant, and its money is the teacher's.
    [Fact]
    public async Task ATeachersPayment_IsTheTeachers_NotTheHallsHost()
    {
        var payment = await ChargeAsync(payee: ConnectionOwner.Practitioner(Teacher));

        Assert.Equal(PaymentReceiptOutcome.Found, (await AskAsync(payment, Teacher)).Outcome);
        Assert.Equal(PaymentReceiptOutcome.NotFound, (await AskAsync(payment, Stranger, staffOf: Tenant)).Outcome);
    }

    [Fact]
    public async Task APaymentThatTookNoMoney_HasNoReceipt_AndMonobankIsNotAsked()
    {
        var payment = await ChargeAsync(settled: false);

        var result = await AskAsync(payment, Payer, clients: [CrmClient]);

        Assert.Equal(PaymentReceiptOutcome.NotFound, result.Outcome);
        Assert.Null(_api.AskedInvoiceId);
    }

    [Fact]
    public async Task WhenThePayeeHasDisconnectedMonobank_TheAnswerIsNotReady()
    {
        var payment = await ChargeAsync();

        var result = await AskAsync(payment, Payer, clients: [CrmClient], credentials: new DisconnectedCredentialResolver());

        Assert.Equal(PaymentReceiptOutcome.NotReady, result.Outcome);
    }

    [Fact]
    public async Task WhenMonobankHasNoneYet_TheAnswerIsNotReady()
    {
        _api.Pdf = null;
        var payment = await ChargeAsync();

        Assert.Equal(PaymentReceiptOutcome.NotReady, (await AskAsync(payment, Payer, clients: [CrmClient])).Outcome);
    }
}

file sealed class DisconnectedCredentialResolver : IPaymentProviderCredentialResolver
{
    public Task<ResolvedProviderCredential> ResolveAsync(ConnectionOwner owner, PaymentProvider provider, CancellationToken cancellationToken)
        => throw new InvalidOperationException("payment.provider_not_connected");
}

internal sealed class ReceiptMonobankApi : IMonobankApiClient
{
    public byte[]? Pdf { get; set; }
    public string? AskedInvoiceId { get; private set; }

    public Task<byte[]?> GetReceiptAsync(string invoiceId, string merchantToken, CancellationToken cancellationToken)
    {
        AskedInvoiceId = invoiceId;
        return Task.FromResult(Pdf);
    }

    public Task<(string InvoiceId, string PageUrl)> CreateInvoiceAsync(
        long amountKopecks, string description, string orderId, string webHookUrl, string redirectUrl, string merchantToken,
        bool saveCard, string? walletId, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<MonobankInvoiceStatusResult?> GetInvoiceStatusAsync(string invoiceId, string merchantToken, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    public Task<MonobankCancelResult?> CancelInvoiceAsync(
        string invoiceId, string extRef, long amountKopecks, string merchantToken, CancellationToken cancellationToken)
        => throw new NotSupportedException();
}
