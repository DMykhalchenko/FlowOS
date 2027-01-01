// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Integrations;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace FlowOS.Tests.Component;

// #13976 — a form posted without the circuit: the country, the refusal and the switch are read from the request, never taken from the form.
public sealed class AdDoorTests
{
    private const string Recipient = "space:3f2504e04f8911d39a0c0305e82c3301";
    private const string Field = Recipient + "|click";

    private static DefaultHttpContext Request(string? country = "UA", params string[] cookies)
    {
        var context = new DefaultHttpContext();
        if (country is not null)
            context.Request.Headers["CF-IPCountry"] = country;
        context.Request.Headers.UserAgent = "Mozilla/5.0";
        context.Request.Headers.Cookie = string.Join("; ", cookies);
        return context;
    }

    private static string Consent(string json) => "flowos-consent=" + Uri.EscapeDataString(json);

    [Fact]
    public void AVisitorOfAnAd_GetsAKey_ThatTheBrowserKeeps()
    {
        var context = Request();

        var visitor = AdDoor.VisitorOf(context, Field);

        Assert.Equal((Recipient, "click", "Mozilla/5.0"), (visitor!.RecipientKey, visitor.ClickId, visitor.UserAgent));
        Assert.Contains($"flowos_ad_visitor={visitor.Key}", context.Response.Headers.SetCookie.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AKeyTheBrowserHas_IsKept()
    {
        var key = Guid.NewGuid();

        Assert.Equal(key, AdDoor.VisitorOf(Request("UA", $"flowos_ad_visitor={key}"), Field)!.Key);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("click")]
    [InlineData(Recipient)]
    [InlineData("nobody:1|click")]
    [InlineData(Recipient + "|")]
    [InlineData(Recipient + "|a|b")]
    public void AFieldThatNamesNoVisit_IsNoVisitor(string? field) => Assert.Null(AdDoor.VisitorOf(Request(), field));

    [Theory]
    [InlineData("PL")]
    [InlineData("XX")]
    [InlineData(null)]
    public void ACountryWhereNothingIsSent_IsNoVisitor_AndNoCookie(string? country)
    {
        var context = Request(country);

        Assert.Null(AdDoor.VisitorOf(context, Field));
        Assert.Empty(context.Response.Headers.SetCookie.ToString());
    }

    [Theory]
    [InlineData("""{"analytics":false,"marketing":false,"decided":true}""", false)]
    [InlineData("""{"analytics":true,"decided":true}""", false)]
    [InlineData("""{"marketing":true,"decided":true}""", true)]
    [InlineData("""{"marketing":false,"decided":false}""", true)]
    [InlineData("""{"marketing":false}""", true)]
    [InlineData("not json", true)]
    public void OnlyARefusalOfMarketing_Stops(string consent, bool counts) =>
        Assert.Equal(counts, AdDoor.VisitorOf(Request("UA", Consent(consent)), Field) is not null);

    [Fact]
    public void TheSwitch_StopsItsOwnOwnerOnly()
    {
        Assert.Null(AdDoor.VisitorOf(Request("UA", "flowos_ad_off_" + Recipient.Replace(':', '_') + "=1"), Field));
        Assert.NotNull(AdDoor.VisitorOf(Request("UA", "flowos_ad_off_teacher_3f2504e04f8911d39a0c0305e82c3301=1"), Field));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-key")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public void ACookieThatIsNoKey_IsNoVisitor(string? cookie) => Assert.Null(AdDoor.ParseKey(cookie));
}
