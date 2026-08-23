// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Studios;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// The flag that decides whether production gets written to at all (#4328). Unlike FLOWOS_SEED_PROFILE —
// where an unrecognised value throws, because seeding nothing quietly is the failure (flowos-ops#1085) —
// an unrecognised value here means OFF, and that asymmetry is deliberate: the safe answer to "should I
// write to production?" is no, and a typo that provisioned a studio would be the worse failure by far.
public class SyntezProductionProvisionerGateTests
{
    [Theory]
    [InlineData("1")]
    [InlineData("true")]
    [InlineData("TRUE")]
    [InlineData("yes")]
    [InlineData(" 1 ")]
    public void IsEnabled_OnlyForAnExplicitAffirmative(string flag) =>
        Assert.True(SyntezProductionProvisioner.IsEnabled(flag));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("0")]
    [InlineData("false")]
    [InlineData("off")]
    [InlineData("ture")]
    [InlineData("syntez")]
    public void IsEnabled_IsFalseForEverythingElseIncludingATypo(string? flag) =>
        Assert.False(SyntezProductionProvisioner.IsEnabled(flag));
}
