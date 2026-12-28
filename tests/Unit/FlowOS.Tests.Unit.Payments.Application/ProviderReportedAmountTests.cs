// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

public sealed class ProviderReportedAmountTests
{
    [Theory]
    [InlineData("500", 50_000L)]
    [InlineData("0.005", 1L)]
    [InlineData("-12.34", -1_234L)]
    [InlineData("92233720368547758.07", long.MaxValue)]
    [InlineData("-92233720368547758.07", -long.MaxValue)]
    public void FromHryvnias_ReadsKopecks_UpToTheLargestALongHolds(string hryvnias, long kopecks) =>
        Assert.Equal(kopecks, ProviderReportedAmount.FromHryvnias(decimal.Parse(hryvnias, System.Globalization.CultureInfo.InvariantCulture)));

    // #12624 — these threw OverflowException on an unauthenticated callback, before its signature was checked.
    [Theory]
    [InlineData("92233720368547758.08")]
    [InlineData("-92233720368547758.08")]
    [InlineData("1000000000000000000")]
    [InlineData("79228162514264337593543950335")]
    public void FromHryvnias_AnAmountPastTheLargest_IsNotReported(string hryvnias) =>
        Assert.Null(ProviderReportedAmount.FromHryvnias(decimal.Parse(hryvnias, System.Globalization.CultureInfo.InvariantCulture)));

    // DEC-446 (#8702) — the figure is kept on the row, and the screens read the sum to return from it.
    [Theory]
    [InlineData(10_000L, PaymentStatus.RefundOwed, 10_000L)]
    [InlineData(35_000L, PaymentStatus.Completed, 35_000L)]
    public void Flag_KeepsTheReportedAmount_AndTheOwedFigureFollowsIt(long reported, PaymentStatus status, long figure)
    {
        var payment = Payment.Create(TenantId.New(), OrderId.New(), PaymentClientId.ForCrmClient(Guid.NewGuid()), "order-1", 35_000, "Test payment",
            provider: PaymentProvider.LiqPay);
        var now = new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);
        payment.MarkCompleted("callback", now);

        ProviderReportedAmount.Flag(payment, reported, now, NullLogger.Instance, "order-1");

        Assert.Equal(reported, payment.ReportedAmountKopecks);
        Assert.Equal(status, payment.Status);
        Assert.Equal(figure, PaymentDto.From(payment).FigureKopecks);
    }
}
