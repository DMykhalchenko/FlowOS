using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Conversion;
using FlowOS.Modules.Platform.Domain.Conversion;
using FlowOS.Web.Components.Pages.Platform.Conversion;
using FlowOS.Web.Platform;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// The conversion lead queue against its canon spec (<c>docs/ui/pages/platform/conversion-leads/spec.md</c>) and the board
/// <c>PlatformLeads</c>: the chips, the list, and the lead panel with its steps and its audited key (#7588 layer 2/2).
/// </summary>
/// <remarks>
/// What a screenshot cannot assert: that a chip switch does not re-query, that a step is offered only where the domain would
/// accept it, that a closed lead offers nothing, and that a non-admin is refused before anything is read.
/// </remarks>
public sealed class ConversionLeadsPageTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private readonly FakeConversionLeadAdminClient _client = new();

    public ConversionLeadsPageTests()
    {
        Services.AddSingleton<IConversionLeadAdminClient>(_client);
        Services.AddSingleton<IPlatformAdminGate>(new StubGate(true));
    }

    [Fact]
    public void NonPlatformAdmin_IsRefused_AndNothingIsEverRead()
    {
        Services.AddSingleton<IPlatformAdminGate>(new StubGate(false));
        _client.All.Add(Lead("private lead"));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("cl-state", cut.Markup));
        Assert.Empty(cut.FindAll(".cl-row-item"));
        Assert.DoesNotContain("private lead", cut.Markup);
        Assert.Equal(0, _client.GetCalls);
    }

    [Fact]
    public void TheChipsAreTheBoardsSets_WithACountOnThree_AndNewIsTheDefault()
    {
        _client.All.AddRange([
            Lead("a"), Lead("b"),
            Lead("c", ConversionLeadStatus.Answered), Lead("d", ConversionLeadStatus.BookingShown), Lead("e", ConversionLeadStatus.BookingShown),
            Lead("f", ConversionLeadStatus.SpaceCreated),
            Lead("g", ConversionLeadStatus.Dismissed)]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cl-row-item").Count));
        var chips = cut.FindAll(".cl-chip");
        Assert.Equal(["New 2", "In progress 3", "Created 1", "Not now"], chips.Select(c => c.TextContent.Trim()));
        Assert.Single(cut.FindAll(".cl-chip-on"));
        Assert.Contains("New", cut.Find(".cl-chip-on").TextContent);
    }

    [Fact]
    public void SwitchingAChip_ShowsItsSet_WithoutReQuerying()
    {
        _client.All.AddRange([Lead("waiting"), Lead("working", ConversionLeadStatus.Answered)]);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-row-item")));
        var calls = _client.GetCalls;

        cut.FindAll(".cl-chip")[1].Click();

        cut.WaitForAssertion(() => Assert.Contains("working", cut.Find(".cl-name").TextContent));
        Assert.Equal(calls, _client.GetCalls);
    }

    [Fact]
    public void NewEmpty_IsTheGoodState_TheOtherChipsAreNeutral()
    {
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("cl-state", cut.Markup));
        var newEmpty = cut.Find(".cl-state").TextContent;

        cut.FindAll(".cl-chip")[3].Click();

        cut.WaitForAssertion(() => Assert.NotEqual(newEmpty, cut.Find(".cl-state").TextContent));
    }

    [Fact]
    public void ARequestLead_ShowsRoleCityAndTheMaskedContact_NeverTheFullOne()
    {
        _client.All.AddRange([
            Lead("Студія «Кора»", role: ConversionLeadRole.Owner, city: "Ужгород", masked: "@k•••a"),
            Lead("Йога-клуб Поділ", role: ConversionLeadRole.Teacher, city: "Київ", masked: "••• 54 10", submitted: Now.AddDays(-1))]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cl-row-item").Count));
        var first = cut.FindAll(".cl-row-item")[0];
        Assert.Contains("owner · Ужгород", first.QuerySelector(".cl-cell-who")!.TextContent);
        Assert.Contains("Telegram", first.QuerySelector(".cl-cell-contact")!.TextContent);
        Assert.Contains("@k•••a", first.QuerySelector(".cl-contact-val")!.TextContent);
        var second = cut.FindAll(".cl-row-item")[1];
        Assert.Contains("teacher · Київ", second.QuerySelector(".cl-cell-who")!.TextContent);
        Assert.Contains("phone", second.QuerySelector(".cl-cell-contact")!.TextContent);
        Assert.Contains("yesterday", second.QuerySelector(".cl-cell-when")!.TextContent);
        Assert.Contains("new", first.QuerySelector(".cl-state-chip")!.TextContent);
    }

    [Fact]
    public void ALeadFromTheEarlierForm_ShowsItsEmailMaskedAndHasNoRole()
    {
        _client.All.Add(Lead("Оксана", email: "you@example.com", city: "Kyiv"));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-row-item")));
        var row = cut.Find(".cl-row-item");
        Assert.Equal("Kyiv", row.QuerySelector(".cl-cell-who .cl-sub-line")!.TextContent);
        Assert.Contains("e-mail", row.QuerySelector(".cl-cell-contact")!.TextContent);
        // D37-G3: the list never carries an address in full, an old-form lead included.
        Assert.Contains("y•••@example.com", row.QuerySelector(".cl-contact-val")!.TextContent);
        Assert.DoesNotContain("you@example.com", cut.Markup);
    }

    [Fact]
    public void AClosedLeadFromTheBoardsForm_HoldsNoContact_AndTheCellSaysSoWithADash()
    {
        _client.All.Add(Lead("Простір «Ліс»", ConversionLeadStatus.SpaceCreated, role: ConversionLeadRole.Student, city: "Одеса"));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".cl-sk")));

        cut.FindAll(".cl-chip")[2].Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-row-item")));
        var cell = cut.Find(".cl-cell-contact");
        Assert.Equal("—", cell.TextContent.Trim());
        Assert.DoesNotContain("e-mail", cell.TextContent);
        Assert.Empty(cell.QuerySelectorAll(".cl-name"));
    }

    [Fact]
    public void TheSearchPill_NarrowsTheLoadedListByNameOrCity_WithoutReQuerying()
    {
        _client.All.AddRange([Lead("Кора"), Lead("Рух")]);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cl-row-item").Count));
        var calls = _client.GetCalls;

        cut.Find(".cl-search-input").Input("рух");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-row-item")));
        Assert.Contains("Рух", cut.Find(".cl-name").TextContent);
        Assert.Equal(calls, _client.GetCalls);
    }

    [Fact]
    public void ThePanelShowsTheFirstLead_AndAClickedRowReplacesIt()
    {
        _client.All.AddRange([Lead("Кора"), Lead("Рух")]);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cl-row-item").Count));
        Assert.Equal("Кора", cut.Find(".plc-title").TextContent);

        cut.FindAll(".cl-row")[1].Click();

        Assert.Equal("Рух", cut.Find(".plc-title").TextContent);
        Assert.Contains("pls--picked", cut.Find(".pls").ClassName);
        Assert.Contains("cl-row-on", cut.FindAll(".cl-row")[1].ClassName);
    }

    [Fact]
    public void ANewLead_OffersOnlyContacted_AndNotNow()
    {
        _client.All.Add(Lead("fresh", masked: "@k•••a"));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-row-item")));

        Assert.Equal(["Contacted"], cut.FindAll(".cl-step-btn").Select(b => b.QuerySelector(".cl-step-name")!.TextContent));
        // DEC-306 / D45-V3: the keys are active; pressed without the reason, the error stands under the reason field and nothing is sent.
        Assert.False(cut.Find(".cl-key-primary").HasAttribute("disabled"));
        Assert.False(cut.FindAll(".cl-key")[1].HasAttribute("disabled"));
        Assert.False(cut.Find(".cl-step-btn").HasAttribute("disabled"));
        Assert.Empty(cut.FindAll(".ffe"));

        cut.Find(".cl-step-btn").Click();

        Assert.Single(cut.FindAll(".ffe"));
        Assert.Equal("true", cut.Find(".cl-reason-in").GetAttribute("aria-invalid"));
        Assert.Empty(_client.Advanced);

        GiveReason(cut);

        Assert.Empty(cut.FindAll(".ffe"));
    }

    [Fact]
    public void TheReason_TravelsWithTheAction_AndIsSpentByIt()
    {
        _client.All.Add(Lead("fresh", masked: "@k•••a"));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-row-item")));

        GiveReason(cut);
        cut.FindAll(".cl-key")[1].Click();

        cut.WaitForAssertion(() => Assert.Equal(["the reason for the audit"], _client.Reasons));
        cut.WaitForAssertion(() => Assert.Equal(string.Empty, cut.Find(".cl-reason-in").GetAttribute("value") ?? string.Empty));
    }

    [Fact]
    public void Contacted_CallsResolve_AndThePanelFollowsTheLeadToInProgress()
    {
        var item = Lead("fresh", masked: "@k•••a");
        _client.All.Add(item);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-row-item")));

        GiveReason(cut);
        cut.Find(".cl-step-btn").Click();

        cut.WaitForAssertion(() => Assert.Equal((item.Id, true), Assert.Single(_client.Resolved)));
        cut.WaitForAssertion(() => Assert.Contains("In progress", cut.Find(".cl-chip-on").TextContent));
        Assert.Equal("fresh", cut.Find(".plc-title").TextContent);
    }

    [Fact]
    public void NotNow_CallsResolveAsDismissed_AndThePanelFollowsTheLeadToNotNow()
    {
        var item = Lead("fresh", masked: "@k•••a");
        _client.All.Add(item);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-row-item")));

        GiveReason(cut);
        cut.FindAll(".cl-key")[1].Click();

        cut.WaitForAssertion(() => Assert.Equal((item.Id, false), Assert.Single(_client.Resolved)));
        cut.WaitForAssertion(() => Assert.Contains("Not now", cut.Find(".cl-chip-on").TextContent));
    }

    [Fact]
    public void AnAnsweredLead_OffersTheScheduleStepAndTheBookingStep_NotTheSpace()
    {
        _client.All.Add(Lead("answered", ConversionLeadStatus.Answered, masked: "••• 54 10"));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".cl-sk")));
        cut.FindAll(".cl-chip")[1].Click();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cl-step-btn").Count));
        var names = cut.FindAll(".cl-step-btn").Select(b => b.QuerySelector(".cl-step-name")!.TextContent).ToList();
        Assert.Contains(names, n => n.Contains("schedule"));
        Assert.Contains(names, n => n.Contains("booking"));
        Assert.DoesNotContain(names, n => n.Contains("Space created"));
    }

    [Fact]
    public void TheScheduleStep_IsOfferedOnce_AndTheBookingStepCallsAdvance()
    {
        var item = Lead("answered", ConversionLeadStatus.Answered, masked: "••• 54 10") with { ScheduleMovedAtUtc = Now.AddHours(-1) };
        _client.All.Add(item);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".cl-sk")));
        cut.FindAll(".cl-chip")[1].Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-step-btn")));
        GiveReason(cut);
        cut.Find(".cl-step-btn").Click();

        cut.WaitForAssertion(() => Assert.Equal((item.Id, ConversionLeadStep.BookingShown), Assert.Single(_client.Advanced)));
    }

    [Fact]
    public void ABookingShownLead_OffersOnlyTheSpaceStep()
    {
        _client.All.Add(Lead("booked", ConversionLeadStatus.BookingShown, masked: "••• 54 10"));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".cl-sk")));
        cut.FindAll(".cl-chip")[1].Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-step-btn")));
        GiveReason(cut);
        cut.Find(".cl-step-btn").Click();

        cut.WaitForAssertion(() => Assert.Equal(ConversionLeadStep.SpaceCreated, Assert.Single(_client.Advanced).Step));
        cut.WaitForAssertion(() => Assert.Contains("Created", cut.Find(".cl-chip-on").TextContent));
    }

    [Fact]
    public void AClosedLead_OffersNoStep_NoKey_AndSaysWhy()
    {
        _client.All.Add(Lead("closed", ConversionLeadStatus.Dismissed));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".cl-sk")));

        cut.FindAll(".cl-chip")[3].Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-row-item")));
        Assert.Empty(cut.FindAll(".cl-step-btn"));
        Assert.All(cut.FindAll(".cl-key"), k => Assert.True(k.HasAttribute("disabled")));
        Assert.NotEmpty(cut.FindAll(".cl-panel-hint"));
    }

    [Fact]
    public void RevealContact_ShowsTheFullValueForThatLeadOnly_AndIsAskedOnce()
    {
        var a = Lead("Кора", masked: "@k•••a");
        var b = Lead("Рух", masked: "@r•••x");
        _client.All.AddRange([a, b]);
        _client.RevealResult = ConversionLeadRevealResult.Ok(LeadContactKind.Telegram, "@kora_studio");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cl-row-item").Count));

        GiveReason(cut);
        cut.Find(".cl-key-primary").Click();

        cut.WaitForAssertion(() => Assert.Contains("@kora_studio", cut.Find(".plc").TextContent));
        Assert.Equal(a.Id, Assert.Single(_client.Revealed));
        Assert.DoesNotContain("@kora_studio", cut.Find(".cl-rows").TextContent);

        cut.FindAll(".cl-row")[1].Click();

        Assert.DoesNotContain("@kora_studio", cut.Markup);
    }

    [Fact]
    public void ARefusedReveal_ShowsAMessage_AndNoContact()
    {
        _client.All.Add(Lead("Кора", masked: "@k•••a"));
        _client.RevealResult = ConversionLeadRevealResult.Fail("conversion.contact_not_kept");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-row-item")));

        GiveReason(cut);
        cut.Find(".cl-key-primary").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert]")));
        Assert.DoesNotContain("conversion.contact_not_kept", cut.Markup);
    }

    [Fact]
    public void ALeadFromTheEarlierForm_HasNoRevealKey_ItsAddressIsAlreadyShown()
    {
        _client.All.Add(Lead("Оксана", email: "you@example.com"));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-row-item")));

        Assert.True(cut.Find(".cl-key-primary").HasAttribute("disabled")); // no contact to reveal: a rule, not the reason
    }

    [Fact]
    public void RefusedStep_ShowsAMessage_AndDoesNotPretendItWorked()
    {
        _client.All.Add(Lead("fresh", masked: "@k•••a"));
        _client.ResolveResult = ConversionLeadResult.Fail("conversion.lead_already_resolved");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-row-item")));

        GiveReason(cut);
        cut.Find(".cl-step-btn").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert]")));
        Assert.DoesNotContain("conversion.lead_already_resolved", cut.Markup);
    }

    [Fact]
    public void AChipAtTheQueryCap_SaysSoWithAPlus_AndOneBelowItDoesNot()
    {
        _client.All.AddRange(Enumerable.Range(0, GetConversionLeadsByStatusQueryHandler.Limit).Select(i => Lead($"new {i}")));
        _client.All.AddRange(Enumerable.Range(0, GetConversionLeadsByStatusQueryHandler.Limit - 1)
            .Select(i => Lead($"working {i}", ConversionLeadStatus.Answered)));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cl-row-item")));
        var chips = cut.FindAll(".cl-chip").Select(c => c.TextContent.Trim()).ToList();
        Assert.Equal($"New {GetConversionLeadsByStatusQueryHandler.Limit}+", chips[0]);
        Assert.Equal($"In progress {GetConversionLeadsByStatusQueryHandler.Limit - 1}", chips[1]);
    }

    [Fact]
    public void AReloadThatFailsPartWay_KeepsEverySetAsItWas()
    {
        _client.All.Add(Lead("fresh", masked: "@k•••a"));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-row-item")));
        _client.ThrowOnCall = _client.GetCalls + 2;

        GiveReason(cut);
        cut.Find(".cl-step-btn").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert]")));
        Assert.Equal("New 1", cut.FindAll(".cl-chip")[0].TextContent.Trim());
        Assert.Single(cut.FindAll(".cl-row-item"));
    }

    [Fact]
    public void TheCitiesOfNinetyDays_AreListedUnderTheRows()
    {
        _client.All.Add(Lead("fresh"));
        _client.Cities = [new ConversionLeadCityCount("Київ", 12), new ConversionLeadCityCount("Львів", 5)];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cl-city").Count));
        Assert.Contains("Київ", cut.Find(".cl-city").TextContent);
        Assert.Contains("12", cut.Find(".cl-city").TextContent);
    }

    private static ConversionLeadQueueRow Lead(
        string name,
        ConversionLeadStatus status = ConversionLeadStatus.Unanswered,
        ConversionLeadRole? role = null,
        string city = "Kyiv",
        string? masked = null,
        string email = "",
        DateTimeOffset? submitted = null) =>
        new(Guid.NewGuid(), name, email, city, null, submitted ?? Now.AddDays(-3), null, null, role, status, masked);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage() =>
        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, AuthState())
            .AddChildContent<ConversionLeadsPage>());

    private static Task<AuthenticationState> AuthState() => Task.FromResult(new AuthenticationState(
        new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "danylo@example.com"), new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())],
            "test"))));

    private sealed class StubGate(bool allow) : IPlatformAdminGate
    {
        public Task<bool> IsPlatformLegalAsync(Task<AuthenticationState>? authenticationStateTask) => IsPlatformAdminAsync(authenticationStateTask);

        public Task<bool> IsPlatformAdminAsync(Task<AuthenticationState>? authenticationStateTask)
            => Task.FromResult(allow);
    }

    // DEC-306: every key that changes a lead, or shows its contact, waits for the reason; this is the operator typing it.
    private static void GiveReason(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) =>
        cut.Find(".cl-reason-in").Input("the reason for the audit");

    private sealed class FakeConversionLeadAdminClient : IConversionLeadAdminClient
    {
        public List<ConversionLeadQueueRow> All { get; } = [];
        public List<(Guid Id, bool Answered)> Resolved { get; } = [];
        public List<(Guid Id, ConversionLeadStep Step)> Advanced { get; } = [];
        public List<Guid> Revealed { get; } = [];
        public List<string> Reasons { get; } = [];
        public ConversionLeadResult ResolveResult { get; set; } = ConversionLeadResult.Ok();
        public ConversionLeadRevealResult RevealResult { get; set; } = ConversionLeadRevealResult.Fail("conversion.contact_not_kept");
        public IReadOnlyList<ConversionLeadCityCount> Cities { get; set; } = [];
        public int GetCalls { get; private set; }
        public int ThrowOnCall { get; set; }

        public Task<IReadOnlyList<ConversionLeadQueueRow>> GetByStatusAsync(
            ConversionLeadStatus status, CancellationToken cancellationToken)
            => GetByStatesAsync([status], cancellationToken);

        public Task<IReadOnlyList<ConversionLeadQueueRow>> GetByStatesAsync(
            IReadOnlyCollection<ConversionLeadStatus> statuses, CancellationToken cancellationToken)
        {
            GetCalls++;
            if (GetCalls == ThrowOnCall)
            {
                throw new InvalidOperationException("reload failed");
            }

            return Task.FromResult<IReadOnlyList<ConversionLeadQueueRow>>([.. All.Where(r => statuses.Contains(r.Status))]);
        }

        public Task<ConversionLeadResult> AdvanceAsync(
            Guid leadId, ConversionLeadStep step, OperatorContext @operator, string reason, CancellationToken cancellationToken)
        {
            Reasons.Add(reason);
            Advanced.Add((leadId, step));
            Replace(leadId, row => step switch
            {
                ConversionLeadStep.ScheduleMoved => row with { ScheduleMovedAtUtc = Now },
                ConversionLeadStep.BookingShown => row with { Status = ConversionLeadStatus.BookingShown },
                _ => row with { Status = ConversionLeadStatus.SpaceCreated, MaskedContact = null },
            });
            return Task.FromResult(ConversionLeadResult.Ok());
        }

        public Task<ConversionLeadRevealResult> RevealContactAsync(
            Guid leadId, OperatorContext @operator, string reason, CancellationToken cancellationToken)
        {
            Reasons.Add(reason);
            Revealed.Add(leadId);
            return Task.FromResult(RevealResult);
        }

        public Task<IReadOnlyList<ConversionLeadCityCount>> GetCitiesAsync(CancellationToken cancellationToken)
            => Task.FromResult(Cities);

        public Task<ConversionLeadResult> ResolveAsync(
            Guid leadId, bool answered, OperatorContext @operator, string reason, CancellationToken cancellationToken)
        {
            Reasons.Add(reason);
            Resolved.Add((leadId, answered));
            if (ResolveResult.Success)
            {
                Replace(leadId, row => answered
                    ? row with { Status = ConversionLeadStatus.Answered }
                    : row with { Status = ConversionLeadStatus.Dismissed, MaskedContact = null });
            }

            return Task.FromResult(ResolveResult);
        }

        private void Replace(Guid id, Func<ConversionLeadQueueRow, ConversionLeadQueueRow> change)
        {
            var index = All.FindIndex(r => r.Id == id);
            All[index] = change(All[index]);
        }
    }
}
