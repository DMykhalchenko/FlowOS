using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Tests.Component;

// #10905 — prod 19.11: a Monobank `failure` and, three minutes later, a `success` on the same invoice; nothing in the log said how the payment became Failed.
// Each transition now names the payment, the order, the tenant, the provider's status and code, and previous -> new status.
public sealed class MonobankCallbackApplierLogTests
{
    private static readonly DateTimeOffset Day = new(2026, 11, 19, 8, 25, 0, TimeSpan.Zero);

    private sealed class CapturingLogger : ILogger
    {
        public List<(LogLevel Level, string Text)> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Lines.Add((logLevel, formatter(state, exception)));
    }

    private static Payment AMonobankPayment(TenantId tenant, string invoice)
    {
        var payment = Payment.Create(tenant, OrderId.New(), PaymentClientId.ForCrmClient(Guid.NewGuid()), Guid.NewGuid().ToString(), 50000, "Yoga class");
        payment.AttachMonobankInvoice(new MonobankInvoiceId(invoice), "https://pay.monobank.ua/x", Day);
        return payment;
    }

    [Fact]
    public void AFailureThenALateSuccess_LeaveALineEach_NamingPaymentOrderTenantStatusesAndCode()
    {
        var logger = new CapturingLogger();
        var tenant = TenantId.New();
        var payment = AMonobankPayment(tenant, "inv-1");
        var now = Day;

        MonobankCallbackApplier.ApplyPaymentStatus(payment, "failure", "63", "{}", true, now, logger, "inv-1");
        payment.LapseAfterFailure(now.AddMinutes(1));
        MonobankCallbackApplier.ApplyPaymentStatus(payment, "success", null, "{}", true, now.AddMinutes(3), logger, "inv-1");

        var failure = Assert.Single(logger.Lines, l => l.Text.Contains("reported failure", StringComparison.Ordinal));
        Assert.Contains("Pending -> Failed", failure.Text, StringComparison.Ordinal);
        Assert.Contains("errCode 63", failure.Text, StringComparison.Ordinal);
        Assert.Contains(payment.Id.Value.ToString(), failure.Text, StringComparison.Ordinal);
        Assert.Contains(payment.OrderId.ToString(), failure.Text, StringComparison.Ordinal);
        Assert.Contains(tenant.Value.ToString(), failure.Text, StringComparison.Ordinal);

        var late = Assert.Single(logger.Lines, l => l.Level == LogLevel.Warning && l.Text.Contains("AFTER payment", StringComparison.Ordinal));
        Assert.Contains("Failed at", late.Text, StringComparison.Ordinal);
        Assert.Contains("63", late.Text, StringComparison.Ordinal);
    }

    // #10908 — inside the grace window the success completes the payment, and the line says how long after the failure.
    [Fact]
    public void ASuccessInsideTheGrace_SaysItCompletedAndHowLongAfterTheFailure()
    {
        var logger = new CapturingLogger();
        var payment = AMonobankPayment(TenantId.New(), "inv-g");
        var now = Day;

        MonobankCallbackApplier.ApplyPaymentStatus(payment, "failure", "63", "{}", true, now, logger, "inv-g");
        MonobankCallbackApplier.ApplyPaymentStatus(payment, "success", null, "{}", true, now.AddMinutes(3), logger, "inv-g");

        Assert.Equal(PaymentStatus.Completed, payment.Status);
        var line = Assert.Single(logger.Lines, l => l.Level == LogLevel.Warning && l.Text.Contains("grace window had not elapsed", StringComparison.Ordinal));
        Assert.Contains("00:03:00", line.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void ADuplicateFailure_SaysItChangedNothing()
    {
        var logger = new CapturingLogger();
        var payment = AMonobankPayment(TenantId.New(), "inv-2");
        var now = Day;

        MonobankCallbackApplier.ApplyPaymentStatus(payment, "failure", "63", "{}", true, now, logger, "inv-2");
        MonobankCallbackApplier.ApplyPaymentStatus(payment, "failure", "63", "{}", true, now.AddSeconds(5), logger, "inv-2");

        Assert.Contains(logger.Lines, l => l.Text.Contains("(no change)", StringComparison.Ordinal));
    }
}
