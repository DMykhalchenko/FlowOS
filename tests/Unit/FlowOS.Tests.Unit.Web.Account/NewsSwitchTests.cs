// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Web.Booking;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// DEC-457 (#14021) — on by default; what a form posts and carries back tells a switch left on from one turned on.
public sealed class NewsSwitchTests
{
    [Theory]
    [InlineData(null, true, "left")]
    [InlineData(null, false, "")]
    [InlineData(true, false, "true")]
    [InlineData(true, true, "true")]
    [InlineData(false, true, "")]
    public void WhatTheFormPosts(bool? choice, bool byDefault, string posted) => Assert.Equal(posted, NewsSwitch.Posted(choice, byDefault));

    [Theory]
    [InlineData("true", MarketingConsentBasis.TurnedOn)]
    [InlineData("left", MarketingConsentBasis.LeftOn)]
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData("yes", null)]
    public void WhatTheDoorRecords(string? posted, MarketingConsentBasis? basis) => Assert.Equal(basis, NewsSwitch.BasisOf(posted));

    // The way back after a wrong code: off stays off, the person's own yes stays theirs, «left on» is the default again.
    [Theory]
    [InlineData("", false)]
    [InlineData("true", true)]
    [InlineData("left", null)]
    public void WhatComesBackToTheForm(string posted, bool? choice) => Assert.Equal(choice, NewsSwitch.Restore(NewsSwitch.Carried(posted)));

    [Theory]
    [InlineData("UA", true)]
    [InlineData("US", true)]
    [InlineData("PL", false)]
    [InlineData("GB", false)]
    [InlineData("CH", false)]
    [InlineData("XX", false)]
    [InlineData("", false)]
    public void TheSwitchStartsOn_OutsideTheEea_TheUkAndSwitzerland_ForAKnownCountry(string country, bool on)
    {
        var request = new DefaultHttpContext().Request;
        request.Headers["CF-IPCountry"] = country;

        Assert.Equal(on, NewsSwitchDefault.ForRequest(request));
        Assert.Equal(on, new NewsSwitchDefault(new HttpContextAccessor { HttpContext = request.HttpContext }).On);
    }

    [Fact]
    public void WithoutARequest_TheSwitchStartsOff() => Assert.False(new NewsSwitchDefault(new HttpContextAccessor()).On);
}
