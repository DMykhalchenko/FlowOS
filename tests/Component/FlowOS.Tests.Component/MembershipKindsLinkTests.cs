// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;

namespace FlowOS.Tests.Component;

// Board Memberships (D52-M3): the «Абонементи» cell ends with one row that leads to the catalogue of kinds in the settings.
public sealed class MembershipKindsLinkTests : FlowOSTestContext
{
    [Fact]
    public void LeadsToTheKindsCategoryOfTheSettings_AndNamesHowMany()
    {
        var cut = Render<MembershipKindsLink>(p => p.Add(c => c.Count, 3));

        Assert.Equal("/settings?active=membership-plans", cut.Find("a.mkl").GetAttribute("href"));
        Assert.Contains("· 3", cut.Find(".mkl-n").TextContent);
        Assert.Empty(cut.FindAll(".mkl-where"));
        Assert.NotNull(cut.Find(".mkl-go"));
    }

    [Fact]
    public void WithNoCount_StillLeadsThere_WithoutClaimingANumber()
    {
        var cut = Render<MembershipKindsLink>();

        Assert.NotNull(cut.Find("a.mkl"));
        Assert.Empty(cut.FindAll(".mkl-n"));
    }

    [Fact]
    public void ZeroKinds_SaysZero()
    {
        var cut = Render<MembershipKindsLink>(p => p.Add(c => c.Count, 0));

        Assert.Contains("· 0", cut.Find(".mkl-n").TextContent);
    }
}
