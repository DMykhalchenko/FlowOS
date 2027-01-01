using System.Security.Claims;
using Bunit;
using FlowOS.Web.Components;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Drafts;
using FlowOS.Web.Memberships;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12603 (D52-X88; boards TeacherBuyPlanGift, TeacherGiftAwaiting, PublicProfileGiftPlans): a teacher's plan ordered as a gift. No payment on the page: the order waits for the teacher.
public sealed class TeacherGiftBuyPageTests : FlowOSTestContext
{
    private const string Slug = "olena";

    private static readonly Guid Teacher = Guid.NewGuid();
    private static readonly Guid Buyer = Guid.NewGuid();
    private static readonly TeacherMembershipPlanDto Plan = new(Guid.NewGuid(), "Базовий", 4, false, 30, 80000, true, PlanScope.Group, GiftValidMonths: 6);

    private readonly ITeacherGiftClient _gifts = Substitute.For<ITeacherGiftClient>();
    private readonly KeptDrafts _drafts = new();

    public TeacherGiftBuyPageTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;   // a refused form asks form-order.js which field is first (FlowFormSummary)
        var practitioners = Substitute.For<IPractitionerClient>();
        practitioners.GetPublicProfileBySlugAsync(Slug, Arg.Any<CancellationToken>())
            .Returns(new PublicPractitionerProfileDto(Guid.NewGuid(), Teacher, "Olena", Slug, [], [], null));
        _gifts.GetGiftablePlansAsync(new PlatformActorId(Teacher), Arg.Any<CancellationToken>()).Returns([Plan]);
        Services.AddSingleton(practitioners);
        Services.AddSingleton(_gifts);
        Services.AddScoped<IDraftStore>(_ => _drafts);
    }

    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();

    private IRenderedComponent<TeacherGiftBuyPage> RenderPage(bool signedIn, Guid? orderId = null)
    {
        var user = new ClaimsPrincipal(signedIn
            ? new ClaimsIdentity([new Claim(FlowClaimTypes.PlatformActorId, Buyer.ToString())], "test")
            : new ClaimsIdentity());
        if (orderId is { } id)
            Nav.NavigateTo($"/p/{Slug}/buy/{Plan.Id}?order={id}");

        return Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
                .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
                .AddChildContent<TeacherGiftBuyPage>(cps => cps
                    .Add(p => p.Slug, Slug)
                    .Add(p => p.PlanId, Plan.Id)))
            .FindComponent<TeacherGiftBuyPage>();
    }

    private static TeacherGiftOrderDto Order(Guid? planId = null) => new(
        Guid.NewGuid(), Teacher, planId ?? Plan.Id, 4, false, "Базовий", 80000, 6, "Марія", null,
        TeacherGiftOrderStatus.AwaitingPayment, new DateTimeOffset(2030, 3, 1, 10, 0, 0, TimeSpan.Zero), new DateTimeOffset(2030, 3, 8, 10, 0, 0, TimeSpan.Zero));

    [Fact]
    public void AnAnonymousBuyer_IsSentToSignIn_AndTheWordsWaitInTheTab()
    {
        var cut = RenderPage(signedIn: false);
        cut.Find("input[name=gift-recipient]").Change("Марія");

        cut.Find("[data-testid=teacher-gift-order]").Click();

        Assert.EndsWith($"/account/sign-in?returnUrl={Uri.EscapeDataString($"/p/{Slug}/buy/{Plan.Id}")}", Nav.Uri);
        Assert.Equal("Марія", System.Text.Json.JsonSerializer.Deserialize<GiftPurchaseFields>(Assert.Single(_drafts.Kept).Value)!.RecipientName);
        Assert.DoesNotContain(_gifts.ReceivedCalls(), c => c.GetMethodInfo().Name == nameof(ITeacherGiftClient.OrderAsync));
    }

    [Fact]
    public void Ordering_SendsTheBuyersWords_AndOpensTheOrder()
    {
        var order = Order();
        _gifts.OrderAsync(new PlatformActorId(Teacher), Plan.Id, new PlatformActorId(Buyer), "Марія", Arg.Any<string?>(), Arg.Any<CancellationToken>(), Arg.Any<Guid?>()).Returns(order);
        var cut = RenderPage(signedIn: true);
        cut.Find("input[name=gift-recipient]").Change("Марія");

        cut.Find("[data-testid=teacher-gift-order]").Click();

        cut.WaitForAssertion(() => Assert.EndsWith($"/p/{Slug}/buy/{Plan.Id}?order={order.Id}", Nav.Uri));
        Assert.Equal((new PlatformActorId(Teacher), order.Id), Assert.Single(AdConversions.Ordered));
    }

    [Fact]
    public void WithoutARecipient_NothingIsOrdered()
    {
        var cut = RenderPage(signedIn: true);

        cut.Find("[data-testid=teacher-gift-order]").Click();

        Assert.DoesNotContain(_gifts.ReceivedCalls(), c => c.GetMethodInfo().Name == nameof(ITeacherGiftClient.OrderAsync));
        Assert.Empty(AdConversions.Ordered);
    }

    [Fact]
    public void TheBuyersOrder_SaysItWaitsForTheTeacher_EvenOnceThePlanIsOffSale()
    {
        var order = Order();
        _gifts.GetOrderAsync(order.Id, new PlatformActorId(Buyer), Arg.Any<CancellationToken>()).Returns(order);
        _gifts.GetGiftablePlansAsync(new PlatformActorId(Teacher), Arg.Any<CancellationToken>()).Returns([]);

        var cut = RenderPage(signedIn: true, orderId: order.Id);

        Assert.Contains("Olena", cut.Find("[data-testid=teacher-gift-awaiting]").TextContent, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("[data-testid=teacher-gift-order]"));
        Assert.Equal($"/p/{Slug}", cut.Find(".tgb-back").GetAttribute("href"));
        Assert.Equal($"/me/messages/c/new?with={Teacher}", cut.Find(".tgb-key").GetAttribute("href"));
    }

    [Fact]
    public void AnOrderOfAnotherPlan_IsNotShownHere()
    {
        var order = Order(planId: Guid.NewGuid());
        _gifts.GetOrderAsync(order.Id, new PlatformActorId(Buyer), Arg.Any<CancellationToken>()).Returns(order);

        var cut = RenderPage(signedIn: true, orderId: order.Id);

        Assert.Empty(cut.FindAll("[data-testid=teacher-gift-awaiting]"));
        Assert.NotEmpty(cut.FindAll("[data-testid=teacher-gift-order]"));
    }

    [Fact]
    public void APlanThatIsNotSoldAsAGift_IsNotFound()
    {
        _gifts.GetGiftablePlansAsync(new PlatformActorId(Teacher), Arg.Any<CancellationToken>()).Returns([]);

        var cut = RenderPage(signedIn: true);

        Assert.NotEmpty(cut.FindAll("[data-testid=teacher-gift-not-found]"));
    }

    [Fact]
    public void AConfirmedOrder_ShowsTheGiftAndItsLink_NotTheWaiting()
    {
        var order = Order() with { Status = TeacherGiftOrderStatus.Confirmed, GiftCode = "K7Q2M9XR4TBW", GiftValidUntil = new DateTimeOffset(2030, 9, 1, 20, 0, 0, TimeSpan.Zero) };
        _gifts.GetOrderAsync(order.Id, new PlatformActorId(Buyer), Arg.Any<CancellationToken>()).Returns(order);

        var cut = RenderPage(signedIn: true, orderId: order.Id);

        Assert.Contains("Марія", cut.Find("[data-testid=teacher-gift-bought]").TextContent, StringComparison.Ordinal);
        Assert.Contains("Olena", cut.Find("[data-testid=gift-card]").TextContent, StringComparison.Ordinal);
        Assert.NotEmpty(cut.FindAll("[data-testid=gift-link]"));
        Assert.Empty(cut.FindAll("[data-testid=teacher-gift-awaiting]"));
        Assert.Empty(cut.FindAll("[data-testid=teacher-gift-order]"));
    }

    [Theory]
    [InlineData(TeacherGiftOrderStatus.Cancelled)]
    [InlineData(TeacherGiftOrderStatus.Lapsed)]
    public void AClosedOrder_SaysSo_AndOffersToWriteAndToOrderAgain(TeacherGiftOrderStatus status)
    {
        var order = Order() with { Status = status };
        _gifts.GetOrderAsync(order.Id, new PlatformActorId(Buyer), Arg.Any<CancellationToken>()).Returns(order);

        var cut = RenderPage(signedIn: true, orderId: order.Id);

        Assert.NotEmpty(cut.FindAll("[data-testid=teacher-gift-closed]"));
        Assert.Empty(cut.FindAll("[data-testid=teacher-gift-awaiting]"));
        Assert.Equal($"/me/messages/c/new?with={Teacher}", cut.Find(".tgb-link").GetAttribute("href"));
        Assert.Equal($"/p/{Slug}/buy/{Plan.Id}", cut.Find(".tgb-key").GetAttribute("href"));
    }

    [Fact]
    public void AClosedOrderOfAPlanTakenOffSale_OffersNoSecondOrder()
    {
        var order = Order() with { Status = TeacherGiftOrderStatus.Lapsed };
        _gifts.GetOrderAsync(order.Id, new PlatformActorId(Buyer), Arg.Any<CancellationToken>()).Returns(order);
        _gifts.GetGiftablePlansAsync(new PlatformActorId(Teacher), Arg.Any<CancellationToken>()).Returns([]);

        var cut = RenderPage(signedIn: true, orderId: order.Id);

        Assert.NotEmpty(cut.FindAll("[data-testid=teacher-gift-closed]"));
        Assert.Empty(cut.FindAll(".tgb-key"));
    }

    [Fact]
    public void TheSheet_ListsTheGiftPlans_EachOpeningItsGiftPage()
    {
        var cut = Render<PublicTeacherGiftPlans>(p => p
            .Add(c => c.Plans, [Plan])
            .Add(c => c.OwnerName, "Olena")
            .Add(c => c.BasePath, $"/p/{Slug}"));

        Assert.Equal($"/p/{Slug}/buy/{Plan.Id}", Assert.Single(cut.FindAll(".tg-row")).GetAttribute("href"));
    }

    private sealed class KeptDrafts : IDraftStore
    {
        public Dictionary<(Guid, string, string), string> Kept { get; } = [];

        public string FieldKey(Guid actorId, string screen, string obj) => $"{actorId}|{screen}|{obj}";

        public ValueTask<string?> LoadAsync(Guid actorId, string screen, string obj) => ValueTask.FromResult(Kept.GetValueOrDefault((actorId, screen, obj)));

        public ValueTask<bool> SaveAsync(Guid actorId, string screen, string obj, string value, DraftFieldAttributes field)
        {
            Kept[(actorId, screen, obj)] = value;
            return ValueTask.FromResult(true);
        }

        public ValueTask ClearAsync(Guid actorId, string screen, string obj)
        {
            Kept.Remove((actorId, screen, obj));
            return ValueTask.CompletedTask;
        }
    }
}
