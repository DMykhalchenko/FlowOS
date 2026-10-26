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
/// The conversion lead queue and its resolved history (#5982), against its canon spec
/// (<c>docs/ui/pages/platform/conversion-leads/spec.md</c>).
/// </summary>
/// <remarks>
/// What a screenshot cannot assert: that switching filter re-queries by status rather than filtering an
/// already-loaded list, that a resolved row offers no action, and that the unanswered filter is what a
/// non-admin is refused before ever being read.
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
    public void NonPlatformAdmin_IsRefused_AndNoStatusIsEverRead()
    {
        Services.AddSingleton<IPlatformAdminGate>(new StubGate(false));
        _client.ByStatus[ConversionLeadStatus.Unanswered] = [Item("private lead")];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("cl-state", cut.Markup));
        Assert.Empty(cut.FindAll(".cl-row-item"));
        Assert.DoesNotContain("private lead", cut.Markup);
        Assert.Equal(0, _client.GetCalls);
    }

    [Fact]
    public void DefaultFilter_IsUnanswered_AndRowsOfferBothActions()
    {
        _client.ByStatus[ConversionLeadStatus.Unanswered] = [Item("Оксана")];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-row-item")));
        Assert.Equal(ConversionLeadStatus.Unanswered, Assert.Single(_client.RequestedStatuses));
        Assert.Equal(2, cut.Find(".cl-row-item").QuerySelectorAll(".cl-act").Length);
        Assert.Empty(cut.FindAll(".cl-resolved"));
    }

    [Fact]
    public void SwitchingToAnsweredFilter_ReQueries_AndRowsOfferNoAction_AndShowTheResolutionLine()
    {
        _client.ByStatus[ConversionLeadStatus.Unanswered] = [Item("waiting")];
        _client.ByStatus[ConversionLeadStatus.Answered] =
            [Item("resolved", resolvedBy: "danylo@example.com", resolvedAt: Now.AddDays(-1))];
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-row-item")));

        cut.FindAll(".seg-item")[1].Click();

        cut.WaitForAssertion(() => Assert.Contains(ConversionLeadStatus.Answered, _client.RequestedStatuses));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".cl-act")));
        Assert.Contains("danylo@example.com", cut.Find(".cl-resolved").TextContent);
    }

    [Fact]
    public void UnansweredEmpty_IsTheGoodState_ResolvedHistoryEmpty_IsNeutral()
    {
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("cl-state", cut.Markup));
        var unansweredEmpty = cut.Find(".cl-state").TextContent;

        cut.FindAll(".seg-item")[2].Click();

        cut.WaitForAssertion(() => Assert.Contains(ConversionLeadStatus.Dismissed, _client.RequestedStatuses));
        var dismissedEmpty = cut.Find(".cl-state").TextContent;
        Assert.NotEqual(unansweredEmpty, dismissedEmpty);
    }

    [Fact]
    public void Resolve_CallsTheClient_AndTheRowLeavesTheUnansweredList()
    {
        var item = Item("fresh");
        _client.ByStatus[ConversionLeadStatus.Unanswered] = [item];
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-row-item")));

        cut.Find(".cl-act-primary").Click();

        cut.WaitForAssertion(() => Assert.Equal(item.Id, Assert.Single(_client.Resolved).Id));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".cl-row-item")));
    }

    [Fact]
    public void RefusedResolve_ShowsAMessage_AndDoesNotPretendItWorked()
    {
        var item = Item("fresh");
        _client.ByStatus[ConversionLeadStatus.Unanswered] = [item];
        _client.ResolveResult = ConversionLeadResult.Fail("conversion.lead_already_resolved");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-row-item")));

        cut.Find(".cl-act-primary").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert]")));
        Assert.DoesNotContain("conversion.lead_already_resolved", cut.Markup);
    }

    [Fact]
    public void ARequestLead_ShowsRoleCityAndTheMaskedContact_NeverTheFullOne()
    {
        _client.ByStatus[ConversionLeadStatus.Unanswered] =
        [
            new(Guid.NewGuid(), "Студія «Кора»", string.Empty, "Ужгород", null, Now, null, null,
                ConversionLeadRole.Owner, ConversionLeadStatus.Unanswered, "@k•••a"),
            new(Guid.NewGuid(), "Йога-клуб Поділ", string.Empty, "Київ", null, Now.AddDays(-1), null, null,
                ConversionLeadRole.Teacher, ConversionLeadStatus.Unanswered, "••• 54 10"),
        ];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cl-row-item").Count));
        var first = cut.FindAll(".cl-row-item")[0];
        Assert.Contains("owner · Ужгород", first.QuerySelector(".cl-cell-who")!.TextContent);
        Assert.Contains("Telegram", first.QuerySelector(".cl-cell-contact")!.TextContent);
        Assert.Contains("@k•••a", first.QuerySelector(".cl-contact-val")!.TextContent);
        var second = cut.FindAll(".cl-row-item")[1];
        Assert.Contains("teacher · Київ", second.QuerySelector(".cl-cell-who")!.TextContent);
        Assert.Contains("phone", second.QuerySelector(".cl-cell-contact")!.TextContent);
        Assert.Contains("••• 54 10", second.QuerySelector(".cl-contact-val")!.TextContent);
        Assert.Contains("yesterday", second.QuerySelector(".cl-cell-when")!.TextContent);
        Assert.Contains("new", first.QuerySelector(".cl-state-chip")!.TextContent);
    }

    [Fact]
    public void AClosedLeadFromTheBoardsForm_HoldsNoContact_AndTheCellSaysSoWithADash()
    {
        _client.ByStatus[ConversionLeadStatus.Answered] =
        [
            new(Guid.NewGuid(), "Простір «Ліс»", string.Empty, "Одеса", null, Now.AddDays(-20), "danylo@example.com", Now.AddDays(-2),
                ConversionLeadRole.Student, ConversionLeadStatus.SpaceCreated, MaskedContact: null),
        ];
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".cl-sk")));

        cut.FindAll(".seg-item")[1].Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-row-item")));
        var cell = cut.Find(".cl-cell-contact");
        Assert.Equal("—", cell.TextContent.Trim());
        Assert.DoesNotContain("e-mail", cell.TextContent);
        Assert.Empty(cell.QuerySelectorAll(".cl-name"));
    }

    [Fact]
    public void ALeadFromTheEarlierForm_KeepsItsEmailAndHasNoRole()
    {
        _client.ByStatus[ConversionLeadStatus.Unanswered] = [Item("Оксана")];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-row-item")));
        var row = cut.Find(".cl-row-item");
        Assert.Equal("Kyiv", row.QuerySelector(".cl-cell-who .cl-sub-line")!.TextContent);
        Assert.Contains("e-mail", row.QuerySelector(".cl-cell-contact")!.TextContent);
        Assert.Contains("you@example.com", row.QuerySelector(".cl-contact-val")!.TextContent);
    }

    [Fact]
    public void TheSearchPill_NarrowsTheLoadedListByNameOrCity_WithoutReQuerying()
    {
        _client.ByStatus[ConversionLeadStatus.Unanswered] = [Item("Кора"), Item("Рух")];
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cl-row-item").Count));
        var calls = _client.GetCalls;

        cut.Find(".cl-search-input").Input("рух");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-row-item")));
        Assert.Contains("Рух", cut.Find(".cl-name").TextContent);
        Assert.Equal(calls, _client.GetCalls);
    }

    private static ConversionLeadQueueRow Item(
        string name, string? resolvedBy = null, DateTimeOffset? resolvedAt = null) =>
        new(Guid.NewGuid(), name, "you@example.com", "Kyiv", null, Now.AddDays(-3), resolvedBy, resolvedAt);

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
        public Task<bool> IsPlatformAdminAsync(Task<AuthenticationState>? authenticationStateTask)
            => Task.FromResult(allow);
    }

    private sealed class FakeConversionLeadAdminClient : IConversionLeadAdminClient
    {
        public Dictionary<ConversionLeadStatus, List<ConversionLeadQueueRow>> ByStatus { get; } = new()
        {
            [ConversionLeadStatus.Unanswered] = [],
            [ConversionLeadStatus.Answered] = [],
            [ConversionLeadStatus.Dismissed] = [],
        };

        public List<ConversionLeadStatus> RequestedStatuses { get; } = [];
        public List<(Guid Id, bool Answered)> Resolved { get; } = [];
        public ConversionLeadResult ResolveResult { get; set; } = ConversionLeadResult.Ok();
        public int GetCalls { get; private set; }

        public Task<IReadOnlyList<ConversionLeadQueueRow>> GetByStatusAsync(
            ConversionLeadStatus status, CancellationToken cancellationToken)
        {
            GetCalls++;
            RequestedStatuses.Add(status);
            return Task.FromResult<IReadOnlyList<ConversionLeadQueueRow>>([.. ByStatus[status]]);
        }

        public Task<IReadOnlyList<ConversionLeadQueueRow>> GetByStatesAsync(
            IReadOnlyCollection<ConversionLeadStatus> statuses, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ConversionLeadQueueRow>>([.. statuses.SelectMany(s => ByStatus.GetValueOrDefault(s) ?? [])]);

        public Task<ConversionLeadResult> AdvanceAsync(
            Guid leadId, ConversionLeadStep step, OperatorContext @operator, CancellationToken cancellationToken)
            => Task.FromResult(ConversionLeadResult.Ok());

        public Task<ConversionLeadRevealResult> RevealContactAsync(
            Guid leadId, OperatorContext @operator, CancellationToken cancellationToken)
            => Task.FromResult(ConversionLeadRevealResult.Fail("conversion.contact_not_kept"));

        public Task<IReadOnlyList<ConversionLeadCityCount>> GetCitiesAsync(CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ConversionLeadCityCount>>([]);

        public Task<ConversionLeadResult> ResolveAsync(
            Guid leadId, bool answered, OperatorContext @operator, CancellationToken cancellationToken)
        {
            Resolved.Add((leadId, answered));
            if (ResolveResult.Success)
                ByStatus[ConversionLeadStatus.Unanswered].RemoveAll(x => x.Id == leadId);

            return Task.FromResult(ResolveResult);
        }
    }
}
