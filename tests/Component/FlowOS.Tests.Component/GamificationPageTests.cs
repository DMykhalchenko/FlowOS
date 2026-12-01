using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.Web.Components.Pages.Admin.Gamification;
using FlowOS.Web.Gamification;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #6274 layer 1 — «Нагороди» (board RewardRules): the owner's rules as «за що → що» rows behind Release.Gamification.OwnerRules; flag off keeps the redirect.
public sealed class GamificationPageTests : FlowOSTestContext
{
    private readonly IRewardRulesClient _rules = Substitute.For<IRewardRulesClient>();
    private readonly TenantId _tenantId = new(Guid.NewGuid());

    public GamificationPageTests()
    {
        Services.AddSingleton(_rules);
        _rules.GetRulesAsync(Arg.Any<RewardOwner>(), Arg.Any<CancellationToken>()).Returns([
            new RewardRuleDto(Guid.NewGuid(), RewardTrigger.Attendances, 10, RewardKind.Points, 50, null, true, DateTimeOffset.UnixEpoch),
            new RewardRuleDto(Guid.NewGuid(), RewardTrigger.PlanCompleted, 1, RewardKind.Badge, 0, BadgeSpec.Create("Випускник", "achievement", null), false, DateTimeOffset.UnixEpoch),
        ]);
    }

    [Fact]
    public void FlagOn_ListsTheRulesOfTheOwner_WithTheirSwitchState()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.GamificationOwnerRules));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=reward-rule]").Count));
        var rows = cut.FindAll("[data-testid=reward-rule]");
        Assert.Contains("For 10 visits", rows[0].TextContent);
        Assert.Contains("50 points", rows[0].TextContent);
        Assert.Equal("true", rows[0].QuerySelector("[role=switch]")!.GetAttribute("aria-checked"));
        Assert.Contains("Випускник", rows[1].TextContent);
        Assert.Equal("false", rows[1].QuerySelector("[role=switch]")!.GetAttribute("aria-checked"));
        _rules.Received(1).GetRulesAsync(Arg.Is<RewardOwner>(o => o.Kind == RewardOwnerKind.Studio && o.Id == _tenantId.Value), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void FlagOn_WithNoRules_SaysSo()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.GamificationOwnerRules));
        _rules.GetRulesAsync(Arg.Any<RewardOwner>(), Arg.Any<CancellationToken>()).Returns([]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=rewards-empty]")));
        Assert.Empty(cut.FindAll("[data-testid=reward-rule]"));
    }

    [Fact]
    public void FlagOff_KeepsTheRedirect_AndReadsNothing()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate());

        var cut = RenderPage();

        Assert.Contains("/me/feed?group=", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("[data-testid=reward-rule]"));
        _rules.DidNotReceiveWithAnyArgs().GetRulesAsync(default, default);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("tenant_id", _tenantId.Value.ToString())], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));
        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<GamificationPage>());
    }
}
