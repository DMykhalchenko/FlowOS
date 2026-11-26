// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

public sealed class SmsSpendEstimateTests
{
    [Fact]
    public void Sum_IsCountTimesPrice_RoundedToWholeHryvnias()
    {
        var estimate = SmsSpendEstimate.From(1870, 1.26m);

        Assert.Equal(2356m, estimate.EstimatedUah);
        Assert.Equal(1870, estimate.Codes);
        Assert.Equal(1.26m, estimate.PricePerCodeUah);
    }

    [Fact]
    public void Sum_ChangesWithThePrice_NotWithAConstant()
    {
        Assert.Equal(3740m, SmsSpendEstimate.From(1870, 2m).EstimatedUah);
    }

    [Fact]
    public void NoCodes_IsAKnownZeroSum()
    {
        Assert.Equal(0m, SmsSpendEstimate.From(0, 1.26m).EstimatedUah);
    }
}
