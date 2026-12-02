using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.LiveSignals;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Billing;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Layout;
using FlowOS.Web.Conversations;
using FlowOS.Web.LiveSignals;
using FlowOS.Web.Notifications;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #11996 (boards MeTeacherPro, DeskMenuTeacherPro) — the shell decides who is offered Pro: a teacher with no space of her own whose own subscription grants nothing gets the
// crown key of the «Меню» personal block and the «Акаунт» row, both to her plans page; a teacher who holds Pro gets neither, and a host keeps the space's row and no key.
public sealed class MainLayoutProKeyTests : FlowOSTestContext
{
    private const string TeacherPlans = "/practitioner/settings/billing/plans";
    private static readonly Guid Actor = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Studio = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private readonly ISubscriptionBillingClient _billing = Substitute.For<ISubscriptionBillingClient>();
    private readonly LiveSignalBroker _broker = new(NullLogger<LiveSignalBroker>.Instance);
    private AccountSurface? _surface;

    public MainLayoutProKeyTests()
    {
        JSInterop.Setup<string>("flowosTheme.get").SetResult("light");
        var events = Substitute.For<IPersonalNotificationsClient>();
        events.GetMyUnreadCountAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(NotificationsAdminResult<int>.Success(0)));
        Services.AddSingleton(events);
        Services.AddSingleton<IConversationsClient>(new MainLayoutInboxBellTests.FakeConversations());
        Services.AddSingleton<ILiveSignals>(_broker);
        Services.AddSingleton<ISubscriptionBillingClient>(_billing);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> Render(ClaimsPrincipal user)
    {
        Services.AddSingleton(new CircuitLiveSignals(_broker, new MainLayoutInboxBellTests.FixedUser(user), NullLogger<CircuitLiveSignals>.Instance));
        return Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(x => x.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<MainLayout>(l => l.Add(x => x.Body, (RenderFragment)(b =>
            {
                b.OpenComponent<SurfaceProbe>(0);
                b.AddAttribute(1, nameof(SurfaceProbe.Seen), (Action<AccountSurface?>)(s => _surface = s));
                b.CloseComponent();
            }))));
    }

    private static ClaimsPrincipal Person(bool withTenant) => new(new ClaimsIdentity(withTenant
        ? [new Claim("platform_actor_id", Actor.ToString()), new Claim("tenant_id", Studio.ToString())]
        : [new Claim("platform_actor_id", Actor.ToString())], "test"));

    private void TeacherHoldsPro(bool grants) =>
        _billing.GetForPractitionerAsync(new PlatformActorId(Actor), Arg.Any<CancellationToken>()).Returns(Task.FromResult(View(grants)));

    private void SpaceHoldsPro(bool grants) =>
        _billing.GetForTenantAsync(new TenantId(Studio), Arg.Any<CancellationToken>()).Returns(Task.FromResult(View(grants)));

    private static SubscriptionBillingView View(bool grants) =>
        new(SubscriptionViewState.Active, null, null, null, null, null, CancelRequested: false, GrantsPro: grants);

    [Fact]
    public void ATeacherWithNoSpaceAndNoPro_IsOfferedTheKeyAndTheRow_ToHerPlansPage()
    {
        ViewAs(AppFacet.Teacher);
        TeacherHoldsPro(false);

        var cut = Render(Person(withTenant: false));

        cut.WaitForState(() => _surface?.ProKeyHref is not null);
        Assert.Equal(TeacherPlans, _surface!.ProKeyHref);
        Assert.Equal(TeacherPlans, _surface.ProUpgradeHref);
    }

    [Fact]
    public void ATeacherWhoHoldsPro_IsOfferedNeither()
    {
        ViewAs(AppFacet.Teacher);
        TeacherHoldsPro(true);

        var cut = Render(Person(withTenant: false));

        cut.WaitForState(() => _surface is not null);
        _billing.Received().GetForPractitionerAsync(new PlatformActorId(Actor), Arg.Any<CancellationToken>());
        Assert.Null(_surface!.ProKeyHref);
        Assert.Null(_surface.ProUpgradeHref);
    }

    [Fact]
    public void AHostOfANonProSpace_KeepsTheSpacesRow_AndHasNoKey()
    {
        ViewAs(AppFacet.Host);
        SpaceHoldsPro(false);
        TeacherHoldsPro(false);

        var cut = Render(Person(withTenant: true));

        cut.WaitForState(() => _surface?.ProUpgradeHref is not null);
        Assert.Equal(RoleBasedFeedAssistProviderRoutes.PlanComparison, _surface!.ProUpgradeHref);
        Assert.Null(_surface.ProKeyHref);
    }

    private static class RoleBasedFeedAssistProviderRoutes
    {
        public const string PlanComparison = FlowOS.Web.Feed.RoleBasedFeedAssistProvider.Routes.PlanComparison;
    }

    private sealed class SurfaceProbe : ComponentBase
    {
        [CascadingParameter] private AccountSurface? Surface { get; set; }

        [Parameter] public Action<AccountSurface?> Seen { get; set; } = _ => { };

        protected override void OnParametersSet() => Seen(Surface);
    }
}
