// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Commands;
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
}
