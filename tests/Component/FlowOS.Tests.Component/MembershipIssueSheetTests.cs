// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Memberships;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FlowOS.Tests.Component;

// Board MembershipIssue (#10946): a kind copies its terms into the membership, «Свій варіант» creates no kind, and the payment switch decides whether a sum is reported.
public sealed class MembershipIssueSheetTests : FlowOSTestContext
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly ClientDto Student = new(Guid.NewGuid(), "Катерина", "Кравець", "k@example.com", null, "Active", GdprConsentGiven: true, IsErased: false);
    private static readonly MembershipPlanDto Eight = new(Guid.NewGuid(), "8 занять", 8, false, 60, 160_000, true, PauseDaysAllowed: 14, FirstVisitStartWithinDays: 7);
    private static readonly MembershipPlanDto Unlimited = new(Guid.NewGuid(), "Безліміт", 0, true, 30, 280_000, true);

    private readonly IMembershipAdminClient _client = Substitute.For<IMembershipAdminClient>();
    private MembershipIssued? _issued;

    public MembershipIssueSheetTests()
    {
        _client.GetPlansAsync(Tenant, true, Arg.Any<CancellationToken>()).Returns([Eight, Unlimited]);
        _client.CreateMembershipAsync(default, default, default!, default, default, default, default, default, default, default, default).ReturnsForAnyArgs(call =>
            new MembershipDto(Guid.NewGuid(), call.ArgAt<Guid>(1), call.ArgAt<string>(2), call.ArgAt<int>(3), "Active", call.ArgAt<DateTimeOffset>(4), call.ArgAt<DateTimeOffset>(5)));
        Services.AddScoped(_ => _client);
    }

    private IRenderedComponent<MembershipIssueSheet> Render(bool canTakePayment = true) =>
        Render<MembershipIssueSheet>(p => p
            .Add(c => c.TenantId, Tenant)
            .Add(c => c.PresetClient, Student)
            .Add(c => c.CanTakePayment, canTakePayment)
            .Add(c => c.OnIssued, EventCallback.Factory.Create<MembershipIssued>(this, i => _issued = i)));

    private DockKey Key(string label) => Services.GetRequiredService<ShellDockState>().Current!.Keys!.Single(k => k.Label == label);

    [Fact]
    public void ListsTheActiveKinds_NameTermAndPrice_AndTheCustomOptionLast()
    {
        var cut = Render();

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".mis-opt").Count));
        Assert.Contains("14", cut.FindAll(".mis-opt")[0].TextContent);
        Assert.Contains("1", cut.FindAll(".mis-opt-price")[0].TextContent);
        Assert.Empty(cut.FindAll(".mis-opt-price").Skip(2));
    }

    // D52-X6 (#11183) — creating a kind starts at the label «Вид абонемента», on its right (board MembershipIssue), not as a row after the kinds.
    [Fact]
    public void NewKind_IsALinkOnTheRightOfTheLabel_ThatComesBackWithTheStudent()
    {
        var cut = Render();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".mis-opt").Count));

        var link = cut.Find(".mis-kind-head a.mis-new");
        Assert.Equal("+ New kind", link.TextContent.Trim());
        var href = link.GetAttribute("href")!;
        Assert.StartsWith("/admin/memberships/plans/new?returnUrl=", href);
        var back = Uri.UnescapeDataString(href["/admin/memberships/plans/new?returnUrl=".Length..]);
        Assert.Equal($"/me/feed?group=memberships&issue=true&for={Student.Id}", back);
        Assert.Empty(cut.FindAll(".mis-opt a"));
    }

    [Fact]
    public void ReturningFromTheNewKindForm_ChoosesThatKind()
    {
        var cut = Render<MembershipIssueSheet>(p => p
            .Add(c => c.TenantId, Tenant)
            .Add(c => c.PresetClient, Student)
            .Add(c => c.PresetPlanId, Unlimited.Id));

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".mis-opt").Count));
        var chosen = cut.FindAll(".mis-opt").Where(o => o.GetAttribute("aria-checked") == "true").ToList();
        Assert.Single(chosen);
        Assert.Contains("Unlimited", chosen[0].TextContent, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void NothingChosen_IssueIsNotOffered()
    {
        var cut = Render();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".mis-opt").Count));

        Assert.False(Key("Issue").Enabled);
    }

    [Fact]
    public async Task IssuingFromAKind_CopiesItsTerms_IntoTheMembership()
    {
        var cut = Render();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".mis-opt").Count));
        cut.FindAll(".mis-opt")[0].Click();

        await cut.InvokeAsync(() => Key("Issue").OnClick.InvokeAsync());

        await _client.Received(1).CreateMembershipAsync(
            Tenant, Student.Id, "8 занять", 8, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), false, Arg.Any<CancellationToken>(), 14, 7, Eight.Id);
        var call = _client.ReceivedCalls().Single(c => c.GetMethodInfo().Name == nameof(IMembershipAdminClient.CreateMembershipAsync));
        var from = (DateTimeOffset)call.GetArguments()[4]!;
        var until = (DateTimeOffset)call.GetArguments()[5]!;
        Assert.Equal(59, (until - from).TotalDays);
        Assert.Equal("8 занять", _issued!.PlanName);
    }

    [Fact]
    public async Task StartingToday_IssuesWithoutTheFirstVisitRule()
    {
        var cut = Render();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".mis-opt").Count));
        cut.FindAll(".mis-opt")[0].Click();
        cut.FindAll(".mis-pill")[0].Click();

        await cut.InvokeAsync(() => Key("Issue").OnClick.InvokeAsync());

        await _client.Received(1).CreateMembershipAsync(
            Tenant, Student.Id, "8 занять", 8, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), false, Arg.Any<CancellationToken>(), 14, null, Eight.Id);
    }

    [Fact]
    public async Task Custom_IssuesTheTypedTerms_AndCreatesNoKind()
    {
        var cut = Render();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".mis-opt").Count));
        cut.FindAll(".mis-opt")[2].Click();

        cut.Find("input[name=membership-issue-name]").Change("Для Катерини");
        cut.Find("input[name=membership-issue-visits]").Change("5");
        cut.Find("input[name=membership-issue-days]").Change("45");
        Assert.False(Key("Issue").Enabled);   // the payment is on and no sum is typed yet: the price of a custom variant is that sum
        cut.Find(".mis-switch").Click();
        Assert.True(Key("Issue").Enabled);

        await cut.InvokeAsync(() => Key("Issue").OnClick.InvokeAsync());

        await _client.Received(1).CreateMembershipAsync(
            Tenant, Student.Id, "Для Катерини", 5, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), false, Arg.Any<CancellationToken>(), null, null, null);
        await _client.DidNotReceiveWithAnyArgs().CreatePlanAsync(default, default!, default, default, default, default, default);
    }

    [Fact]
    public async Task PaymentOn_ReportsTheSum_AndOff_ReportsNone()
    {
        var on = Render();
        on.WaitForAssertion(() => Assert.Equal(3, on.FindAll(".mis-opt").Count));
        on.FindAll(".mis-opt")[0].Click();
        Assert.Equal("true", on.Find(".mis-switch").GetAttribute("aria-checked"));
        Assert.Equal("1600", on.Find(".mis-amount").GetAttribute("value"));
        await on.InvokeAsync(() => Key("Issue").OnClick.InvokeAsync());
        Assert.Equal(1600m, _issued!.AmountUah);

        _issued = null;
        var off = Render();
        off.WaitForAssertion(() => Assert.Equal(3, off.FindAll(".mis-opt").Count));
        off.FindAll(".mis-opt")[0].Click();
        off.Find(".mis-switch").Click();
        await off.InvokeAsync(() => Key("Issue").OnClick.InvokeAsync());
        Assert.Null(_issued!.AmountUah);
    }

    [Fact]
    public void WithoutAnOnlineRail_NoPaymentSwitchIsOffered()
    {
        var cut = Render(canTakePayment: false);
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".mis-opt").Count));
        cut.FindAll(".mis-opt")[0].Click();

        Assert.Empty(cut.FindAll(".mis-switch"));
    }

    // Brushka's review of #10978: any failure of the client leaves the key live (not only the domain's refusal), and «0» or «abc» in the optional day fields is a mistake the key waits on, never «no rule».
    [Fact]
    public async Task AClientThatThrows_LeavesTheKeyLive_AndSaysSo()
    {
        var cut = Render();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".mis-opt").Count));
        cut.FindAll(".mis-opt")[0].Click();
        _client.CreateMembershipAsync(default, default, default!, default, default, default, default, default, default, default, default)
            .ThrowsAsyncForAnyArgs(new TimeoutException("db"));

        await cut.InvokeAsync(() => Key("Issue").OnClick.InvokeAsync());

        Assert.True(Key("Issue").Enabled);
        Assert.NotEmpty(cut.FindAll(".mis-error"));
        Assert.Null(_issued);
    }

    [Theory]
    [InlineData("membership-issue-pause", "0")]
    [InlineData("membership-issue-pause", "abc")]
    [InlineData("membership-issue-first-visit", "61")]
    public void AnOptionalDayFieldThatIsNeitherEmptyNorInRange_DisablesIssue_AndSaysWhy(string field, string value)
    {
        var cut = Render();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".mis-opt").Count));
        cut.FindAll(".mis-opt")[2].Click();
        cut.Find("input[name=membership-issue-name]").Change("Own");
        cut.Find("input[name=membership-issue-visits]").Change("5");
        cut.Find(".mis-switch").Click();
        Assert.True(Key("Issue").Enabled);

        cut.Find($"input[name={field}]").Change(value);

        Assert.False(Key("Issue").Enabled);
        Assert.NotEmpty(cut.FindAll(".mis-error"));
    }

    // #10989 — the board's student row: «Учень · Катерина К. ›» is ONE row; the picker is closed while a student is chosen, opens from the row, and is open from the start when none is.
    [Fact]
    public void TheStudentIsOneRow_AndThePickerOpensFromIt()
    {
        var cut = Render();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".mis-opt").Count));

        Assert.Contains("Катерина Кравець", cut.Find(".mis-row-v").TextContent);
        Assert.Empty(cut.FindAll(".flow-client-picker"));

        cut.Find(".mis-row").Click();

        Assert.NotEmpty(cut.FindAll(".flow-client-picker"));
        Assert.Equal("true", cut.Find(".mis-row").GetAttribute("aria-expanded"));
    }

    [Fact]
    public void WithNoStudent_ThePickerIsOpenFromTheStart_AndTheRowSaysChoose()
    {
        var cut = Render<MembershipIssueSheet>(p => p.Add(c => c.TenantId, Tenant));
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".mis-opt").Count));

        Assert.NotEmpty(cut.FindAll(".flow-client-picker"));
        Assert.Equal("Choose", cut.Find(".mis-row-v").TextContent.Trim());
    }

    // The board's kind rows carry a radio ring; the chosen one is filled (the ring is `.mis-dot`, the fill its `aria-checked` parent).
    [Fact]
    public void EachKindHasARadioRing_AndTheCustomOneToo()
    {
        var cut = Render();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".mis-opt").Count));

        Assert.Equal(3, cut.FindAll(".mis-opt .mis-dot").Count);
        cut.FindAll(".mis-opt")[1].Click();
        Assert.Equal("true", cut.FindAll(".mis-opt")[1].GetAttribute("aria-checked"));
        Assert.Equal("false", cut.FindAll(".mis-opt")[0].GetAttribute("aria-checked"));
    }

    // «8 занять», not «Занять: 8»: the count and the word of the language, with the Ukrainian forms 1 / 2–4 / 5–20 / 21.
    [Theory]
    [InlineData("uk", 1, "1 заняття")]
    [InlineData("uk", 3, "3 заняття")]
    [InlineData("uk", 8, "8 занять")]
    [InlineData("uk", 12, "12 занять")]
    [InlineData("uk", 21, "21 заняття")]
    [InlineData("en", 1, "1 visit")]
    [InlineData("en", 8, "8 visits")]
    public void TheKindNameIsTheCountAndTheWordOfTheLanguage(string culture, int visits, string expected)
    {
        var previous = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo(culture);
        try
        {
            var plan = new MembershipPlanDto(Guid.NewGuid(), "x", visits, false, 30, 100_000, true);
            _client.GetPlansAsync(Tenant, true, Arg.Any<CancellationToken>()).Returns([plan]);

            var cut = Render();

            cut.WaitForAssertion(() => Assert.Equal(expected, cut.Find(".mis-opt-name").TextContent.Trim()));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = previous;
        }
    }
}
