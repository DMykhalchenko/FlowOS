using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Pages.Admin.Memberships;
using FlowOS.Web.Localization;
using FlowOS.Web.Memberships;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Tests.Component;

// #3731 — the MembershipPlan admin create/edit form. Mirrors CreateProductPageTests: §4a flat line-fields,
// Save on the contextual dock, no danger key (a plan is withdrawn via Status, never deleted).
public sealed class CreateMembershipPlanPageTests : FlowOSTestContext
{
    private readonly FakeMembershipAdminClient _client = new();

    public CreateMembershipPlanPageTests()
    {
        Services.AddSingleton<IMembershipAdminClient>(_client);
        BrowserCannotOrderFormFields();
    }

    [Fact]
    public void Create_ByCount_CallsCreatePlan_WithNoStatusChange_BecauseDefaultHolds()
    {
        var tenantId = Guid.NewGuid();
        var cut = RenderCreatePage(tenantId);

        cut.Find("input[name=plan-name]").Change("8 visits a month");
        cut.Find("input[name=plan-visits]").Change("8");
        cut.Find("input[name=plan-validity-days-2]").Change("30");
        cut.Find("input[name=plan-price]").Change("1200");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.True(_client.CreateCalled);
            Assert.Equal("8 visits a month", _client.CreatedName);
            Assert.Equal(8, _client.CreatedVisitCount);
            Assert.False(_client.CreatedIsUnlimited);
            Assert.Equal(30, _client.CreatedValidityDays);
            Assert.Equal(120000, _client.CreatedPriceKopecks);
        });
        // Create defaults to «У продажу» (IsActive: true) — the form must not issue a needless
        // second SetPlanActiveAsync round-trip when the default already holds.
        Assert.False(_client.SetActiveCalled);
    }

    // #7772 — «Строк, днів» carried the NameRequired attribute message, so an empty form told the host to
    // «Вкажіть назву» under a field that is not the name.
    // D52-M2 (#9665, layer 4) — the live card at the right of «Новий вид абонемента»: name as its title, then visits, term, price
    // and what the plan is available for, on every field.
    [Fact]
    public void LiveCard_FollowsTheFields()
    {
        var cut = RenderCreatePage(Guid.NewGuid());
        var card = () => cut.Find(".flow-create-summary").TextContent;
        Assert.Contains("New membership plan", card());
        Assert.Contains("not chosen yet", card());
        Assert.Contains("Group classes", card());

        cut.Find("input[name=plan-name]").Change("8 visits a month");
        cut.Find("input[name=plan-visits]").Change("8");
        cut.Find("input[name=plan-validity-days-2]").Change("30");
        cut.Find("input[name=plan-price]").Change("1200");

        Assert.Contains("8 visits a month", card());
        Assert.Contains("30 days", card());
        Assert.Contains("1200 ₴", card());
        Assert.DoesNotContain("not chosen yet", card());
    }

    [Fact]
    public void Create_EmptyForm_EachFieldSaysItsOwnReason_NotTheNameOne()
    {
        var cut = RenderCreatePage(Guid.NewGuid());

        cut.Find("form").Submit();

        var messages = cut.FindAll(".lf-msg-text").Select(m => m.TextContent.Trim()).ToList();
        Assert.Contains(ValidationMessages.ValidityDaysRequired, messages);
        Assert.Contains(ValidationMessages.NameRequired, messages);
        Assert.Equal(1, messages.Count(m => m == ValidationMessages.NameRequired));
        Assert.NotEqual(ValidationMessages.NameRequired, ValidationMessages.ValidityDaysRequired);
    }

    // #7780 — [MaxLength(128)] with no message resource printed the framework's English text with a property name.
    [Fact]
    public void Create_NameOver128Characters_SaysItInTheLocalizedWords()
    {
        var cut = RenderCreatePage(Guid.NewGuid());

        cut.Find("input[name=plan-name]").Change(new string('x', 140));
        cut.Find("input[name=plan-visits]").Change("8");
        cut.Find("input[name=plan-validity-days-2]").Change("30");
        cut.Find("input[name=plan-price]").Change("1200");
        cut.Find("form").Submit();

        var messages = cut.FindAll(".lf-msg-text").Select(m => m.TextContent.Trim()).ToList();
        Assert.Contains(ValidationMessages.NameMaxLength, messages);
        Assert.DoesNotContain(messages, m => m.Contains("must be a string", StringComparison.Ordinal));
        Assert.False(_client.CreateCalled);
    }

    [Fact]
    public void Create_DefaultsToNotCoveringIndividualSessions()
    {
        var cut = RenderCreatePage(Guid.NewGuid());

        cut.Find("input[name=plan-name]").Change("8 visits");
        cut.Find("input[name=plan-visits]").Change("8");
        cut.Find("input[name=plan-validity-days-2]").Change("30");
        cut.Find("input[name=plan-price]").Change("1200");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.True(_client.CreateCalled));
        Assert.False(_client.CreatedCoversIndividual);
    }

    [Fact]
    public void Create_CoveredIndividualSessions_IsSentToTheClient()
    {
        var cut = RenderCreatePage(Guid.NewGuid());

        cut.Find("input[name=plan-name]").Change("8 visits");
        cut.Find("input[name=plan-visits]").Change("8");
        cut.Find("input[name=plan-validity-days-2]").Change("30");
        cut.Find("input[name=plan-price]").Change("1200");
        cut.Find("button[name=plan-scope-individual]").Click();
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.True(_client.CreateCalled));
        Assert.True(_client.CreatedCoversIndividual);
    }

    [Fact]
    public void Create_ShowsFiveSwitches_OnlyGroupOnByDefault()
    {
        var cut = RenderCreatePage(Guid.NewGuid());

        var switches = cut.FindAll("button[role=switch][name^=plan-scope-]");
        Assert.Equal(5, switches.Count);
        Assert.Equal(["true", "false", "false", "false", "false"], switches.Select(b => b.GetAttribute("aria-checked")));
    }

    [Fact]
    public void Create_EveryAreaToggled_SavesTheWholeScope()
    {
        var cut = RenderCreatePage(Guid.NewGuid());

        cut.Find("input[name=plan-name]").Change("8 visits");
        cut.Find("input[name=plan-visits]").Change("8");
        cut.Find("input[name=plan-validity-days-2]").Change("30");
        cut.Find("input[name=plan-price]").Change("1200");
        foreach (var slug in new[] { "individual", "online", "events", "offsite" })
            cut.Find($"button[name=plan-scope-{slug}]").Click();
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.True(_client.CreateCalled));
        Assert.Equal(PlanScopes.All, _client.CreatedScope);
    }

    [Fact]
    public void Create_OnlyOffsite_IsRefusedAndNotSent()
    {
        var cut = RenderCreatePage(Guid.NewGuid());

        cut.Find("input[name=plan-name]").Change("8 visits");
        cut.Find("input[name=plan-visits]").Change("8");
        cut.Find("input[name=plan-validity-days-2]").Change("30");
        cut.Find("input[name=plan-price]").Change("1200");
        cut.Find("button[name=plan-scope-offsite]").Click();
        cut.Find("button[name=plan-scope-group]").Click();
        cut.Find("form").Submit();

        Assert.False(_client.CreateCalled);
        Assert.NotEmpty(cut.FindAll(".flow-inline-message-error"));
    }

    [Fact]
    public void Edit_LoadsTheStoredScopeIntoTheSwitches()
    {
        var id = Guid.NewGuid();
        _client.Plans = [new MembershipPlanDto(id, "Mix", 8, false, 30, 120000, true, Scope: PlanScope.Online | PlanScope.Offsite)];

        var cut = RenderEditPage(Guid.NewGuid(), id);

        cut.WaitForAssertion(() =>
            Assert.Equal(["false", "false", "true", "false", "true"],
                cut.FindAll("button[role=switch][name^=plan-scope-]").Select(b => b.GetAttribute("aria-checked"))));
    }

    [Fact]
    public void Edit_PreFillsIndividualCoverage_AndKeepsItOnSave()
    {
        var id = Guid.NewGuid();
        _client.Plans = [new MembershipPlanDto(id, "8 visits a month", 8, false, 30, 120000, true, Scope: PlanScope.Group | PlanScope.Individual)];

        var cut = RenderEditPage(Guid.NewGuid(), id);
        cut.WaitForAssertion(() =>
            Assert.Equal("8 visits a month", cut.Find("input[name=plan-name]").GetAttribute("value")));
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.True(_client.UpdateCalled));
        Assert.True(_client.LastUpdateCoversIndividual);
    }

    [Fact]
    public void Create_Unlimited_HidesVisitsField_AndSendsZero()
    {
        var tenantId = Guid.NewGuid();
        var cut = RenderCreatePage(tenantId);

        cut.Find("input[name=plan-name]").Change("Unlimited month");
        cut.FindAll("button").First(b => b.TextContent.Contains("Unlimited", StringComparison.OrdinalIgnoreCase)).Click();
        Assert.Empty(cut.FindAll("input[name=plan-visits]"));

        cut.Find("input[name=plan-validity-days]").Change("30");
        cut.Find("input[name=plan-price]").Change("2000");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.True(_client.CreatedIsUnlimited);
            Assert.Equal(0, _client.CreatedVisitCount);
        });
    }

    // Owner 2026-11-18 (#8312): a new plan is always on sale — the board PlanNew draws no «Статус»; the pair is for an edit.
    [Fact]
    public void Create_HasNoStatusPair_AndTheNewPlanIsNeverWithdrawn()
    {
        var cut = RenderCreatePage(Guid.NewGuid());

        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent.Contains("Withdrawn", StringComparison.OrdinalIgnoreCase));
        cut.Find("input[name=plan-name]").Change("Trial");
        cut.Find("input[name=plan-visits]").Change("1");
        cut.Find("input[name=plan-validity-days-2]").Change("7");
        cut.Find("input[name=plan-price]").Change("100");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.True(_client.CreateCalled));
        Assert.False(_client.SetActiveCalled);
    }

    // Board PlanNew: «Учні побачать · групові · онлайн» — the areas the switches have on, in short words.
    [Fact]
    public void TheSeenByLine_NamesTheAreasTheSwitchesHaveOn()
    {
        var cut = RenderCreatePage(Guid.NewGuid());

        var line = cut.Find("[data-testid=plan-seen-by]").TextContent;

        Assert.Contains("group", line, StringComparison.OrdinalIgnoreCase);
    }

    // #10732 (audit class К5) — a failed read of the plan is an error with a retry, never the empty form; the retry fills the form once the read works.
    [Fact]
    public void Edit_WhenTheReadFails_ShowsAnErrorWithARetry_AndNoEmptyForm_ThenTheRetryFillsTheForm()
    {
        var id = Guid.NewGuid();
        _client.Plans = [new MembershipPlanDto(id, "8 visits a month", 8, false, 30, 120000, true)];
        _client.FailingReads = 1;

        var cut = RenderEditPage(Guid.NewGuid(), id);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert]")));
        Assert.Empty(cut.FindAll("input[name=plan-name]"));
        Assert.False(cut.FindComponent<FlowOS.Web.Components.Shared.FlowCreatePanel>().Instance.CanSave);

        cut.Find("[role=alert] button").Click();

        cut.WaitForAssertion(() => Assert.Equal("8 visits a month", cut.Find("input[name=plan-name]").GetAttribute("value")));
    }

    [Fact]
    public void Edit_PreFills_FieldsFromLoadedPlan()
    {
        var tenantId = Guid.NewGuid();
        var id = Guid.NewGuid();
        _client.Plans = [new MembershipPlanDto(id, "8 visits a month", 8, false, 30, 120000, true)];

        var cut = RenderEditPage(tenantId, id);

        cut.WaitForAssertion(() =>
            Assert.Equal("8 visits a month", cut.Find("input[name=plan-name]").GetAttribute("value")));
        Assert.Equal("8", cut.Find("input[name=plan-visits]").GetAttribute("value"));
        Assert.Equal("30", cut.Find("input[name=plan-validity-days-2]").GetAttribute("value"));
        Assert.Equal("1200", cut.Find("input[name=plan-price]").GetAttribute("value"));
    }

    [Fact]
    public void Edit_Save_CallsUpdatePlan_AndSkipsSetActive_WhenStatusUnchanged()
    {
        var tenantId = Guid.NewGuid();
        var id = Guid.NewGuid();
        _client.Plans = [new MembershipPlanDto(id, "8 visits a month", 8, false, 30, 120000, true)];

        var cut = RenderEditPage(tenantId, id);
        cut.WaitForAssertion(() =>
            Assert.Equal("8 visits a month", cut.Find("input[name=plan-name]").GetAttribute("value")));

        cut.Find("input[name=plan-name]").Change("12 visits a month");
        cut.Find("input[name=plan-visits]").Change("12");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.True(_client.UpdateCalled);
            Assert.False(_client.CreateCalled);
            Assert.Equal(id, _client.LastUpdatePlanId);
            Assert.Equal("12 visits a month", _client.LastUpdateName);
            Assert.Equal(12, _client.LastUpdateVisitCount);
        });
        Assert.False(_client.SetActiveCalled);   // status stayed active — no second call
    }

    // D52 board PlanNew (#10847): «Пауза, днів» — a number sets the allowance, an empty field leaves the plan without a rule, 0 sells no pause.
    [Theory]
    [InlineData("14", 14)]
    [InlineData("0", 0)]
    [InlineData("", null)]
    public void Create_PauseDays_AreSentAsTheAllowance_EmptyIsNoRule(string text, int? expected)
    {
        var cut = RenderCreatePage(Guid.NewGuid());

        cut.Find("input[name=plan-name]").Change("8 visits a month");
        cut.Find("input[name=plan-visits]").Change("8");
        cut.Find("input[name=plan-validity-days-2]").Change("30");
        cut.Find("input[name=plan-price]").Change("1200");
        cut.Find("input[name=plan-pause-days]").Change(text);
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.True(_client.CreateCalled);
            Assert.Equal(expected, _client.CreatedPauseDays);
        });
    }

    [Theory]
    [InlineData("366")]
    [InlineData("-1")]
    [InlineData("abc")]
    public void Create_PauseDaysOutOfRange_IsRefusedUnderTheFieldAndNotSent(string text)
    {
        var cut = RenderCreatePage(Guid.NewGuid());

        cut.Find("input[name=plan-name]").Change("8 visits a month");
        cut.Find("input[name=plan-visits]").Change("8");
        cut.Find("input[name=plan-validity-days-2]").Change("30");
        cut.Find("input[name=plan-price]").Change("1200");
        cut.Find("input[name=plan-pause-days]").Change(text);
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Contains("between 0 and 365", cut.Markup));
        Assert.False(_client.CreateCalled);
    }

    [Fact]
    public void Edit_LoadsTheStoredPauseAllowance_AndSavesAChangedOne()
    {
        var id = Guid.NewGuid();
        _client.Plans = [new MembershipPlanDto(id, "8 visits a month", 8, false, 30, 120000, true, PauseDaysAllowed: 7)];

        var cut = RenderEditPage(Guid.NewGuid(), id);
        cut.WaitForAssertion(() =>
            Assert.Equal("7", cut.Find("input[name=plan-pause-days]").GetAttribute("value")));

        cut.Find("input[name=plan-pause-days]").Change("");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.True(_client.UpdateCalled);
            Assert.Equal(new PlanPauseAllowanceEdit(null), _client.LastUpdatePause);
        });
    }

    // Board PlanNewTerms (#10848, DEC-419): «З першого заняття» opens «Не пізніше, днів після купівлі»; «З дня купівлі» sends no rule.
    [Fact]
    public void Create_FromThePurchase_SendsNoFirstVisitWindow()
    {
        var cut = RenderCreatePage(Guid.NewGuid());

        cut.Find("input[name=plan-name]").Change("8 visits a month");
        cut.Find("input[name=plan-visits]").Change("8");
        cut.Find("input[name=plan-validity-days-2]").Change("30");
        cut.Find("input[name=plan-price]").Change("1200");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.True(_client.CreateCalled);
            Assert.Null(_client.CreatedFirstVisitWithin);
        });
        Assert.Empty(cut.FindAll("input[name=plan-first-visit-within]"));
    }

    [Fact]
    public void Create_FromTheFirstVisit_SendsTheLatestStart()
    {
        var cut = RenderCreatePage(Guid.NewGuid());

        cut.Find("input[name=plan-name]").Change("8 visits a month");
        cut.Find("input[name=plan-visits]").Change("8");
        cut.Find("input[name=plan-validity-days-2]").Change("30");
        cut.Find("input[name=plan-price]").Change("1200");
        cut.FindAll("[role=group][aria-labelledby=cmp-start-title] button, [role=group][aria-labelledby=cmp-start-title] [role=tab]")[1].Click();
        cut.Find("input[name=plan-first-visit-within]").Change("7");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.True(_client.CreateCalled);
            Assert.Equal(7, _client.CreatedFirstVisitWithin);
        });
    }

    // Review of #10882: the hint never shows a placeholder «N» while the field is empty.
    [Fact]
    public void FromTheFirstVisit_TheHintHasNoPlaceholderUntilTheLimitIsTyped()
    {
        var cut = RenderCreatePage(Guid.NewGuid());
        cut.FindAll("[role=group][aria-labelledby=cmp-start-title] button, [role=group][aria-labelledby=cmp-start-title] [role=tab]")[1].Click();

        Assert.DoesNotContain(" N ", cut.Find(".cmp-start .cmp-pause-hint").TextContent);

        cut.Find("input[name=plan-first-visit-within]").Change("7");
        Assert.Contains("7", cut.Find(".cmp-start .cmp-pause-hint").TextContent);
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("61")]
    public void Create_FromTheFirstVisit_WithoutAValidLatestStart_IsRefusedAndNotSent(string text)
    {
        var cut = RenderCreatePage(Guid.NewGuid());

        cut.Find("input[name=plan-name]").Change("8 visits a month");
        cut.Find("input[name=plan-visits]").Change("8");
        cut.Find("input[name=plan-validity-days-2]").Change("30");
        cut.Find("input[name=plan-price]").Change("1200");
        cut.FindAll("[role=group][aria-labelledby=cmp-start-title] button, [role=group][aria-labelledby=cmp-start-title] [role=tab]")[1].Click();
        cut.Find("input[name=plan-first-visit-within]").Change(text);
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Contains("between 1 and 60", cut.Markup));
        Assert.False(_client.CreateCalled);
    }

    [Fact]
    public void Edit_LoadsTheStoredFirstVisitWindow_AndSwitchingBackClearsIt()
    {
        var id = Guid.NewGuid();
        _client.Plans = [new MembershipPlanDto(id, "8 visits a month", 8, false, 30, 120000, true, FirstVisitStartWithinDays: 7)];

        var cut = RenderEditPage(Guid.NewGuid(), id);
        cut.WaitForAssertion(() =>
            Assert.Equal("7", cut.Find("input[name=plan-first-visit-within]").GetAttribute("value")));

        cut.FindAll("[role=group][aria-labelledby=cmp-start-title] button, [role=group][aria-labelledby=cmp-start-title] [role=tab]")[0].Click();
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.True(_client.UpdateCalled);
            Assert.Equal(new PlanFirstVisitStartEdit(null), _client.LastUpdateFirstVisitStart);
        });
    }

    // D52-X6 (#11183) — «+ Новий вид» on the form «Новий абонемент» sends the person here with `returnUrl`; saving the kind returns to that form with the new kind named.
    [Fact]
    public void Create_FromTheIssueForm_ReturnsToIt_WithTheNewKindNamed()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        var client = Guid.NewGuid();
        nav.NavigateTo($"/admin/memberships/plans/new?returnUrl={Uri.EscapeDataString($"/me/feed?group=memberships&issue=true&for={client}")}");
        var cut = RenderCreatePage(Guid.NewGuid());
        FillValid(cut);

        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            var back = new Uri(nav.Uri);
            Assert.Equal("/me/feed", back.AbsolutePath);
            var query = System.Web.HttpUtility.ParseQueryString(back.Query);
            Assert.Equal("memberships", query["group"]);
            Assert.Equal("true", query["issue"]);
            Assert.Equal(client.ToString(), query["for"]);
            Assert.True(Guid.TryParse(query["plan"], out _));
        });
    }

    [Fact]
    public void Create_WithAnotherOriginAsReturnUrl_StaysOnTheKindsPage()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo($"/admin/memberships/plans/new?returnUrl={Uri.EscapeDataString("https://evil.example/x?y=1")}");
        var cut = RenderCreatePage(Guid.NewGuid());
        FillValid(cut);

        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Equal("/admin/memberships/plans", new Uri(nav.Uri).AbsolutePath));
        Assert.DoesNotContain("evil.example", nav.Uri);
    }

    // Board PlanNewGift (D52-X39, DEC-426, #11551): the group «Подарунок» behind Release.Memberships.Gift.
    private void GiftSaleOn() => Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.MembershipsGift));

    [Fact]
    public void GiftSaleOff_DrawsNoGroup_AndAnEditLeavesTheStoredOfferAlone()
    {
        var id = Guid.NewGuid();
        _client.Plans = [new MembershipPlanDto(id, "8 visits a month", 8, false, 30, 120000, true, GiftValidMonths: 12)];

        var cut = RenderEditPage(Guid.NewGuid(), id);
        cut.WaitForAssertion(() => Assert.Equal("8", cut.Find("input[name=plan-visits]").GetAttribute("value")));

        Assert.Empty(cut.FindAll("[data-testid=plan-gift-group]"));
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.True(_client.UpdateCalled));
        Assert.Null(_client.LastUpdateGiftOffer);
    }

    [Fact]
    public void GiftSale_ANewPlanIsNotAGift_AndAsksNoMonths()
    {
        GiftSaleOn();
        var cut = RenderCreatePage(Guid.NewGuid());

        Assert.Equal("false", cut.Find("button[name=plan-gift]").GetAttribute("aria-checked"));
        Assert.Empty(cut.FindAll("input[name=plan-gift-months]"));
        FillValid(cut);
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.True(_client.CreateCalled));
        Assert.Null(_client.CreatedGiftMonths);
    }

    [Fact]
    public void GiftSale_TurnedOn_OffersSixMonths_AndSendsThem()
    {
        GiftSaleOn();
        var cut = RenderCreatePage(Guid.NewGuid());
        FillValid(cut);

        cut.Find("button[name=plan-gift]").Click();

        Assert.Equal("6", cut.Find("input[name=plan-gift-months]").GetAttribute("value"));
        cut.Find("form").Submit();
        cut.WaitForAssertion(() => Assert.Equal(6, _client.CreatedGiftMonths));
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("37")]
    public void GiftSale_MonthsOutOfRange_AreRefusedUnderTheFieldAndNotSent(string text)
    {
        GiftSaleOn();
        var cut = RenderCreatePage(Guid.NewGuid());
        FillValid(cut);
        cut.Find("button[name=plan-gift]").Click();
        cut.Find("input[name=plan-gift-months]").Change(text);

        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Contains("1 to 36 months", Assert.Single(cut.FindAll(".lf-msg")).TextContent));
        Assert.False(_client.CreateCalled);
    }

    [Fact]
    public void GiftSale_Edit_LoadsTheStoredMonths_AndSwitchingOffTakesThePlanOffGiftSale()
    {
        GiftSaleOn();
        var id = Guid.NewGuid();
        _client.Plans = [new MembershipPlanDto(id, "8 visits a month", 8, false, 30, 120000, true, GiftValidMonths: 12)];

        var cut = RenderEditPage(Guid.NewGuid(), id);
        cut.WaitForAssertion(() => Assert.Equal("12", cut.Find("input[name=plan-gift-months]").GetAttribute("value")));

        cut.Find("button[name=plan-gift]").Click();
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Equal(new PlanGiftOfferEdit(null), _client.LastUpdateGiftOffer));
    }

    // Boards PlanNewGift / PlanNewTerms (#10850, owner 2026-11-18: the text is PER PLAN): the last group «Умови користування» behind Release.Memberships.PlanTerms.
    private void PlanTermsOn() => Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.MembershipsPlanTerms));

    [Fact]
    public void PlanTermsOff_DrawsNoGroup_AndAnEditLeavesTheStoredTextAlone()
    {
        var id = Guid.NewGuid();
        _client.Plans = [new MembershipPlanDto(id, "8 visits a month", 8, false, 30, 120000, true, TermsText: "Особистий.")];

        var cut = RenderEditPage(Guid.NewGuid(), id);
        cut.WaitForAssertion(() => Assert.Equal("8", cut.Find("input[name=plan-visits]").GetAttribute("value")));

        Assert.Empty(cut.FindAll("[data-testid=plan-terms-group]"));
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.True(_client.UpdateCalled));
        Assert.Null(_client.LastUpdateTerms);
    }

    [Fact]
    public void PlanTerms_ANewPlanSendsTheTextTheStudioTyped()
    {
        PlanTermsOn();
        var cut = RenderCreatePage(Guid.NewGuid());
        FillValid(cut);

        Assert.NotNull(cut.Find("[data-testid=plan-terms-group]"));
        cut.Find("textarea[name=plan-terms-text]").Change("Пауза до 14 днів.");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Equal("Пауза до 14 днів.", _client.CreatedTermsText));
    }

    [Fact]
    public void PlanTerms_ANewPlanWithNoTextSendsNone()
    {
        PlanTermsOn();
        var cut = RenderCreatePage(Guid.NewGuid());
        FillValid(cut);
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.True(_client.CreateCalled));
        Assert.True(string.IsNullOrEmpty(_client.CreatedTermsText));
    }

    [Fact]
    public void PlanTerms_Edit_LoadsTheStoredText_AndClearingItSendsAnEmptyEdit()
    {
        PlanTermsOn();
        var id = Guid.NewGuid();
        _client.Plans = [new MembershipPlanDto(id, "8 visits a month", 8, false, 30, 120000, true, TermsText: "Особистий.")];

        var cut = RenderEditPage(Guid.NewGuid(), id);
        cut.WaitForAssertion(() => Assert.Equal("Особистий.", cut.Find("textarea[name=plan-terms-text]").TextContent));

        cut.Find("textarea[name=plan-terms-text]").Change("");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.True(string.IsNullOrEmpty(_client.LastUpdateTerms?.Text)));
        Assert.NotNull(_client.LastUpdateTerms);
    }

    [Fact]
    public void PlanTerms_ATextOverTheLimit_IsRefusedUnderTheFieldAndNotSent()
    {
        PlanTermsOn();
        var cut = RenderCreatePage(Guid.NewGuid());
        FillValid(cut);
        cut.Find("textarea[name=plan-terms-text]").Change(new string('x', MembershipPlan.TermsTextMaxLength + 1));

        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Contains("up to 2000 characters", Assert.Single(cut.FindAll(".lfa-msg")).TextContent));
        Assert.False(_client.CreateCalled);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderCreatePage(Guid tenantId)
    {
        var authState = Task.FromResult(new AuthenticationState(BuildUser(tenantId)));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CreateMembershipPlanPage>());
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderEditPage(Guid tenantId, Guid planId)
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo($"/admin/memberships/plans/{planId}/edit");

        var authState = Task.FromResult(new AuthenticationState(BuildUser(tenantId)));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CreateMembershipPlanPage>(child => child.Add(p => p.PlanId, planId)));
    }

    private static ClaimsPrincipal BuildUser(Guid tenantId) =>
        new(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Receptionist"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
            new Claim("tenant_id", tenantId.ToString())
        ], "test"));

    // ── D45-V8 (#7650): a refusal that belongs to a field is drawn UNDER it ────────────────────────────────

    private void FillValid(IRenderedComponent<IComponent> cut)
    {
        cut.Find("input[name=plan-name]").Change("8 visits a month");
        cut.Find("input[name=plan-visits]").Change("8");
        cut.Find("input[name=plan-validity-days-2]").Change("30");
        cut.Find("input[name=plan-price]").Change("1200");
    }

    [Fact]
    public void AServerRefusalOfAFieldKey_LandsUnderThatField_NotInAGeneralMessage()
    {
        _client.CreateThrows = "membership.plan_name_invalid";
        var cut = RenderCreatePage(Guid.NewGuid());
        FillValid(cut);

        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            var name = cut.Find("input[name=plan-name]");
            Assert.Equal("true", name.GetAttribute("aria-invalid"));
            Assert.NotNull(name.GetAttribute("aria-describedby"));
            Assert.Single(cut.FindAll(".lf-msg"));
            Assert.Empty(cut.FindAll(".flow-inline-message-error"));
        });
    }

    [Fact]
    public void AServerRefusalOfAGeneralKey_StaysAGeneralMessage()
    {
        _client.CreateThrows = "membership.plan_not_found";
        var cut = RenderCreatePage(Guid.NewGuid());
        FillValid(cut);

        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".flow-inline-message-error")));
        Assert.Empty(cut.FindAll(".lf-msg"));
    }

    [Fact]
    public void AFieldMessageFromTheServer_GoesWhenThePersonEditsThatField()
    {
        _client.CreateThrows = "membership.plan_name_invalid";
        var cut = RenderCreatePage(Guid.NewGuid());
        FillValid(cut);
        cut.Find("form").Submit();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".lf-msg")));

        cut.Find("input[name=plan-name]").Change("A new name");

        Assert.Empty(cut.FindAll(".lf-msg"));
    }

    [Fact]
    public void ARefusalOfVisits_OnAnUnlimitedPlan_IsGeneral_BecauseThereIsNoVisitsFieldToPutItUnder()
    {
        _client.CreateThrows = "membership.plan_visits_invalid";
        var cut = RenderCreatePage(Guid.NewGuid());
        cut.Find("input[name=plan-name]").Change("Unlimited month");
        cut.FindAll("button").First(b => b.TextContent.Contains("Unlimited", StringComparison.OrdinalIgnoreCase)).Click();
        cut.Find("input[name=plan-validity-days]").Change("30");
        cut.Find("input[name=plan-price]").Change("2000");

        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".flow-inline-message-error")));
        Assert.Empty(cut.FindAll(".lf-msg"));
    }

    // #13667 (DEC-451), board PlanNewShared — «Хто користується», behind Release.Memberships.Shared.
    private void SharedOn() => Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.MembershipsShared));

    [Fact]
    public void WithoutTheFlag_TheUsersGroupIsNotDrawn()
    {
        var cut = RenderCreatePage(Guid.NewGuid());

        Assert.Empty(cut.FindAll("[data-testid=plan-users-group]"));
    }

    [Fact]
    public void APlanForSeveralPeople_IsSavedWithItsSeatsAndChildren()
    {
        SharedOn();
        var cut = RenderCreatePage(Guid.NewGuid());
        FillValid(cut);
        cut.FindAll("[data-testid=plan-users-group] button").First(b => b.TextContent.Contains("Several people", StringComparison.Ordinal)).Click();
        cut.Find("input[name=plan-seats]").Change("4");
        cut.Find("[name=plan-children]").Click();

        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Equal((4, true), (_client.CreatedSeats, _client.CreatedAllowsChildren)));
    }

    [Fact]
    public void SeveralPeople_WithOneSeat_IsRefusedUnderTheField()
    {
        SharedOn();
        var cut = RenderCreatePage(Guid.NewGuid());
        FillValid(cut);
        cut.FindAll("[data-testid=plan-users-group] button").First(b => b.TextContent.Contains("Several people", StringComparison.Ordinal)).Click();
        cut.Find("input[name=plan-seats]").Change("1");

        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".lf-msg")));
        Assert.False(_client.CreateCalled);
    }

    private sealed class FakeMembershipAdminClient : IMembershipAdminClient
    {
        public Task<SpaceMembershipMembers?> GetMembersAsync(TenantId tenantId, Guid membershipId, CancellationToken cancellationToken) => Task.FromResult<SpaceMembershipMembers?>(null);
        public Task AddMemberAsync(TenantId tenantId, Guid membershipId, Guid clientId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task RemoveMemberAsync(TenantId tenantId, Guid membershipId, Guid clientId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<TenantGiftView>> GetUnactivatedGiftsAsync(TenantId tenantId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<TenantGiftView>>([]);
        public Task<IReadOnlyList<TenantReturnedGiftView>> GetReturnedGiftsAsync(TenantId tenantId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<TenantReturnedGiftView>>([]);

        public IReadOnlyList<MembershipPlanDto> Plans { get; set; } = [];

        public bool CreateCalled { get; private set; }
        public int CreatedSeats { get; private set; }
        public bool CreatedAllowsChildren { get; private set; }
        public PlanSharingEdit? LastUpdateSharing { get; private set; }
        public string? CreateThrows { get; set; }
        public string CreatedName { get; private set; } = string.Empty;
        public int CreatedVisitCount { get; private set; }
        public bool CreatedIsUnlimited { get; private set; }
        public int CreatedValidityDays { get; private set; }
        public long CreatedPriceKopecks { get; private set; }

        public bool CreatedCoversIndividual { get; private set; }
        public PlanScope CreatedScope { get; private set; }
        public bool LastUpdateCoversIndividual { get; private set; }

        public int? CreatedPauseDays { get; private set; }
        public int? CreatedFirstVisitWithin { get; private set; }
        public PlanFirstVisitStartEdit? LastUpdateFirstVisitStart { get; private set; }
        public PlanPauseAllowanceEdit? LastUpdatePause { get; private set; }
        public int? CreatedGiftMonths { get; private set; }
        public PlanGiftOfferEdit? LastUpdateGiftOffer { get; private set; }
        public string? CreatedTermsText { get; private set; }
        public PlanTermsEdit? LastUpdateTerms { get; private set; }

        public bool UpdateCalled { get; private set; }
        public Guid? LastUpdatePlanId { get; private set; }
        public string LastUpdateName { get; private set; } = string.Empty;
        public int LastUpdateVisitCount { get; private set; }

        public bool SetActiveCalled { get; private set; }
        public bool LastSetActiveValue { get; private set; }

        // #10732 — the first N reads fail, so the error state and its retry can be tested.
        public int FailingReads { get; set; }

        public Task<IReadOnlyDictionary<Guid, int>> GetActiveCountsByPlanAsync(TenantId tenantId, DateTimeOffset notBefore, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyDictionary<Guid, int>>(new Dictionary<Guid, int>());

        public Task<IReadOnlyList<MembershipPlanDto>> GetPlansAsync(TenantId tenantId, bool activeOnly, CancellationToken ct)
        {
            if (FailingReads > 0)
            {
                FailingReads--;
                throw new InvalidOperationException("read failed");
            }

            return Task.FromResult(Plans);
        }

        public Task<MembershipPlanDto> CreatePlanAsync(TenantId tenantId, string name, int visitCount, bool isUnlimited, int validityDays, long priceKopecks, CancellationToken ct, PlanScope scope = PlanScopes.Default, int? pauseDaysAllowed = null, int? firstVisitStartWithinDays = null, int? giftValidMonths = null, string? termsText = null, int seats = 1, bool allowsChildren = false)
        {
            CreateCalled = true;
            if (CreateThrows is not null)
                throw new InvalidOperationException(CreateThrows);
            CreatedCoversIndividual = scope.HasFlag(PlanScope.Individual);
            CreatedScope = scope;
            CreatedName = name;
            CreatedPauseDays = pauseDaysAllowed;
            CreatedFirstVisitWithin = firstVisitStartWithinDays;
            CreatedGiftMonths = giftValidMonths;
            CreatedTermsText = termsText;
            CreatedSeats = seats;
            CreatedAllowsChildren = allowsChildren;
            CreatedVisitCount = visitCount;
            CreatedIsUnlimited = isUnlimited;
            CreatedValidityDays = validityDays;
            CreatedPriceKopecks = priceKopecks;
            return Task.FromResult(new MembershipPlanDto(Guid.NewGuid(), name, visitCount, isUnlimited, validityDays, priceKopecks, IsActive: true));
        }

        public Task<MembershipPlanDto> UpdatePlanAsync(TenantId tenantId, Guid planId, string name, int visitCount, bool isUnlimited, int validityDays, long priceKopecks, CancellationToken ct, PlanScope scope = PlanScopes.Default, PlanPauseAllowanceEdit? pauseAllowance = null, PlanFirstVisitStartEdit? firstVisitStart = null, PlanGiftOfferEdit? giftOffer = null, PlanTermsEdit? terms = null, PlanSharingEdit? sharing = null)
        {
            UpdateCalled = true;
            LastUpdateCoversIndividual = scope.HasFlag(PlanScope.Individual);
            LastUpdatePlanId = planId;
            LastUpdateName = name;
            LastUpdatePause = pauseAllowance;
            LastUpdateFirstVisitStart = firstVisitStart;
            LastUpdateGiftOffer = giftOffer;
            LastUpdateTerms = terms;
            LastUpdateSharing = sharing;
            LastUpdateVisitCount = visitCount;
            return Task.FromResult(new MembershipPlanDto(planId, name, visitCount, isUnlimited, validityDays, priceKopecks, IsActive: true));
        }

        public Task<MembershipPlanDto> SetPlanActiveAsync(TenantId tenantId, Guid planId, bool isActive, CancellationToken ct)
        {
            SetActiveCalled = true;
            LastSetActiveValue = isActive;
            return Task.FromResult(new MembershipPlanDto(planId, string.Empty, 0, false, 0, 0, isActive));
        }

        public Task<PagedResult<MembershipDto>> GetClientMembershipsAsync(TenantId tenantId, Guid clientId, int page, int pageSize, CancellationToken ct) => throw new NotSupportedException();
        public Task<MembershipEditDto?> GetMembershipForEditAsync(TenantId tenantId, Guid membershipId, CancellationToken ct) => throw new NotSupportedException();
        public Task<MembershipDto> CreateMembershipAsync(TenantId tenantId, Guid clientId, string planName, int visits, DateTimeOffset validFrom, DateTimeOffset validUntil, bool isUnlimited, CancellationToken ct, int? pauseDaysAllowed = null, int? firstVisitStartWithinDays = null, Guid? sourcePlanId = null, int seats = 1, bool allowsChildren = false) => throw new NotSupportedException();
        public Task<MembershipDto> UpdateMembershipAsync(TenantId tenantId, Guid membershipId, string planName, int visits, bool isUnlimited, DateTimeOffset validFrom, DateTimeOffset validUntil, CancellationToken ct) => throw new NotSupportedException();
        public Task<MembershipDto> ResumeMembershipAsync(TenantId tenantId, Guid membershipId, CancellationToken ct) => throw new NotSupportedException();
        public Task<MembershipDto> ExtendMembershipAsync(TenantId tenantId, Guid membershipId, DateTimeOffset newValidUntil, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<MembershipDto>> GetExpiringAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<MembershipDto> SuspendMembershipAsync(TenantId tenantId, Guid membershipId, string reasonCode, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<TenantMembershipView>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
    }
}
