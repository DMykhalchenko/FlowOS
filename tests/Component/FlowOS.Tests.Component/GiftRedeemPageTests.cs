// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Memberships;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>D52-X39c (#11551) — `/gift/{Code}`: which of the boards GiftRedeem* each state of a gift reads as, the keys it offers, and what a press does.</summary>
public sealed class GiftRedeemPageTests : FlowOSTestContext
{
    private const string Code = "abcdefghij0123456789AB";
    private const string CircuitAddress = "203.0.113.7";
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly Guid Space = Guid.NewGuid();

    private static GiftDetails Details(string? giver = "Olena", bool unlimited = false, string plan = "8 classes", int? firstVisit = 14, string? wish = "More movement", bool suspended = false) =>
        new(Space, "Breath Space", "breath", suspended, giver, "Maria", wish, new DateTimeOffset(2027, 5, 26, 20, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero), plan, unlimited ? 0 : 8, unlimited, 30, firstVisit,
            PlanScope.Group | PlanScope.Individual | PlanScope.Online | PlanScope.EventsAndWorkshops);

    private sealed class FakeGifts : IGiftRedemptionClient
    {
        public GiftSheet Sheet { get; set; } = new(GiftView.Offer, Details());
        public GiftSheet AfterPress { get; set; } = new(GiftView.Activated, Details());
        public int Reads { get; private set; }
        public List<(string Code, PlatformActorId Actor)> Presses { get; } = [];
        public bool Fail { get; set; }

        public Task<GiftSheet> ReadAsync(string code, PlatformActorId? viewer, CancellationToken cancellationToken)
        {
            Reads++;
            return Task.FromResult(Sheet);
        }

        public Task<GiftSheet> ActivateAsync(string code, PlatformActorId recipient, CancellationToken cancellationToken)
        {
            Presses.Add((code, recipient));
            return Fail ? Task.FromException<GiftSheet>(new InvalidOperationException("boom")) : Task.FromResult(AfterPress);
        }
    }

    private static ClaimsPrincipal SignedIn() => new(new ClaimsIdentity([new Claim(FlowClaimTypes.PlatformActorId, Actor.ToString())], "test"));

    private IRenderedComponent<GiftRedeemPage> RenderGift(FakeGifts gifts, ClaimsPrincipal? user = null, HttpContext? http = null, int permits = 60, bool circuitSpent = false)
    {
        Services.AddScoped<IGiftRedemptionClient>(_ => gifts);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["RateLimiting:GiftLink:LookupPerIpPermitLimit"] = permits.ToString(System.Globalization.CultureInfo.InvariantCulture) })
            .Build();
        var limiter = new GiftLinkRateLimiter(configuration);
        Services.AddSingleton(limiter);
        Services.AddSingleton(new PublicBookingCircuitClientIp { Value = CircuitAddress });
        if (circuitSpent)
            limiter.TryAcquireLookup(CircuitAddress);
        if (http is not null)
        {
            // Spends the one permit, so the page's own lookup is the refused one.
            if (permits == 1)
                limiter.TryAcquireLookup(FlowOS.Web.Security.SecurityExtensions.ResolveClientIp(http));
        }

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user ?? new ClaimsPrincipal(new ClaimsIdentity()))))
            .AddChildContent<CascadingValue<HttpContext?>>(inner => inner
                .Add(p => p.Value, http)
                .AddChildContent<GiftRedeemPage>(page => page.Add(p => p.Code, Code))));

        return cut.FindComponent<GiftRedeemPage>();
    }

    private static IReadOnlyList<(string Text, string? Href)> Keys(IRenderedComponent<GiftRedeemPage> cut) =>
        cut.FindAll(".gr-key").Select(k => (k.TextContent.Trim(), k.GetAttribute("href"))).ToList();

    // #12603 (D52-X88, D52-X92) — a teacher's gift: the teacher where the space stands, the term counted from the activation and shown with the day it would end.
    private static GiftDetails TeacherDetails(string slug = "maria-teacher") =>
        Details(firstVisit: null) with
        {
            TenantId = Guid.Empty,
            StudioName = "Olena Koval",
            StudioSlug = slug,
            FromTeacher = true,
            EndsIfActivatedToday = new DateOnly(2027, 2, 11),
        };

    [Fact]
    public void ATeachersGift_NamesTheTeacher_AndCountsTheTermFromTheActivation()
    {
        var cut = RenderGift(new FakeGifts { Sheet = new(GiftView.Offer, TeacherDetails()) }, SignedIn());

        Assert.StartsWith("Teacher: Olena Koval · ", cut.Find(".gr-lead").TextContent);
        var term = cut.Find(".gr-row--stacked .gr-row-value").TextContent;
        Assert.Equal("Valid for 30 days from the day you activate it — from today if you activate now (until 11 February 2027)", term);
        Assert.Contains("the teacher's rules", cut.Find(".gr-consent").TextContent);
        Assert.Equal([("Activate", null)], Keys(cut));
    }

    [Theory]
    [InlineData("maria-teacher", "/p/maria-teacher")]
    [InlineData("", "/")]
    public void AnActivatedTeachersGift_LeadsToTheTeachersPage_OrHomeWhenThereIsNone(string slug, string href)
    {
        var cut = RenderGift(new FakeGifts { Sheet = new(GiftView.Mine, TeacherDetails(slug)) }, SignedIn());

        Assert.Equal(href, Assert.Single(Keys(cut)).Href);
    }

    [Fact]
    public void TheTeacherThemselves_SeesTheGiftWithNothingToPress()
    {
        var cut = RenderGift(new FakeGifts { Sheet = new(GiftView.Own, TeacherDetails()) }, SignedIn());

        Assert.NotEmpty(cut.FindAll(".gift-card"));
        Assert.Empty(cut.FindAll(".gr-consent"));
        Assert.Equal("/", Assert.Single(Keys(cut)).Href);
    }

    [Fact]
    public void AVisitorNotSignedIn_SeesTheGift_AndTheKeySignsInAndComesBack()
    {
        var cut = RenderGift(new FakeGifts());

        Assert.Equal("Olena is giving you 8 classes", cut.Find(".gr-title").TextContent);
        Assert.Equal("At Breath Space · group, individual, online, events.", cut.Find(".gr-lead").TextContent);
        Assert.Contains("To: Maria · valid until", cut.Find(".gift-card").TextContent);
        Assert.Contains("More movement", cut.Find(".gift-card").TextContent);
        Assert.Equal("30 days from the first class", cut.FindAll(".gr-row-value")[1].TextContent);
        Assert.Contains("sign in", cut.Find(".gr-note").TextContent);
        Assert.Equal(["/terms", "/refund-policy"], cut.FindAll(".gr-consent a").Select(a => a.GetAttribute("href")));
        Assert.Equal([("Sign in and activate", $"/account/sign-in?returnUrl=%2Fgift%2F{Code}")], Keys(cut));
    }

    [Fact]
    public void ASignedInPerson_ActivatesAndReadsThatTheMembershipIsTheirs()
    {
        var gifts = new FakeGifts();
        var cut = RenderGift(gifts, SignedIn());
        Assert.Equal([("Activate", null)], Keys(cut));
        Assert.NotEmpty(cut.FindAll(".gr-consent"));

        cut.Find("button.gr-key").Click();

        Assert.Equal((Code, Actor), (Assert.Single(gifts.Presses).Code, gifts.Presses[0].Actor.Value));
        Assert.Equal("The membership is yours", cut.Find(".gr-title").TextContent);
        Assert.Equal("8 classes · 0 used", cut.FindAll(".gr-row-value")[0].TextContent);
        // D52-X39f — a student has no screen of their memberships: one key, to the space's classes.
        Assert.Equal("8 classes at Breath Space are now yours. Book classes — the membership is used by itself.", cut.Find(".gr-lead").TextContent);
        Assert.Equal([("Choose a class", "/s/breath/classes")], Keys(cut));
        Assert.Empty(cut.FindAll(".gr-card.is-spent"));
        // D52-X39e — who it is from, and that they were told.
        Assert.Equal("A gift from: Olena. We told them you activated it.", cut.Find(".gr-note").TextContent);
    }

    [Fact]
    public void AnActivationFromABuyerWithNoName_SaysTheyWereTold_WithoutNamingThem()
    {
        var gifts = new FakeGifts { AfterPress = new(GiftView.Activated, Details(giver: null)) };
        var cut = RenderGift(gifts, SignedIn());

        cut.Find("button.gr-key").Click();

        Assert.Equal("We told the person who gave it that you activated it.", cut.Find(".gr-note").TextContent);
    }

    [Fact]
    public void AnActivatedUnlimitedPlan_IsSaidWithoutAgreeingWithItsName()
    {
        var gifts = new FakeGifts { AfterPress = new(GiftView.Activated, Details(unlimited: true, plan: "Unlimited month", firstVisit: null)) };
        var cut = RenderGift(gifts, SignedIn());

        cut.Find("button.gr-key").Click();

        Assert.Equal("The membership at Breath Space is now yours. Book classes — it is used by itself.", cut.Find(".gr-lead").TextContent);
        Assert.Equal("Unlimited month", cut.FindAll(".gr-row-value")[0].TextContent);
        Assert.Equal("A gift from: Olena. We told them you activated it.", cut.Find(".gr-note").TextContent);
    }

    [Fact]
    public void ABuyerWithNoName_IsNotNamed()
    {
        var cut = RenderGift(new FakeGifts { Sheet = new(GiftView.Offer, Details(giver: null, wish: null)) });

        Assert.Equal("A gift for you — 8 classes", cut.Find(".gr-title").TextContent);
        Assert.Empty(cut.FindAll(".gift-card__wish"));
    }

    [Theory]
    [InlineData("Unlimited month", "Olena is giving you unlimited month")]
    [InlineData("VIP month", "Olena is giving you VIP month")]
    public void AnUnlimitedPlan_IsNamed_CoversAllClasses_AndRunsFromActivation(string plan, string title)
    {
        var cut = RenderGift(new FakeGifts { Sheet = new(GiftView.Offer, Details(unlimited: true, plan: plan, firstVisit: null)) });

        Assert.Equal(title, cut.Find(".gr-title").TextContent);
        Assert.Equal("At Breath Space · all classes.", cut.Find(".gr-lead").TextContent);
        Assert.Equal(plan, cut.Find(".gift-card__title").TextContent);
        Assert.Equal("30 days from activation", cut.FindAll(".gr-row-value")[1].TextContent);
    }

    [Theory]
    [InlineData(GiftView.Mine, "This gift is already yours", "Choose a class", "/s/breath/classes", false)]
    [InlineData(GiftView.Taken, "The gift is already activated", "Home", "/", false)]
    [InlineData(GiftView.Expired, "The gift no longer works", "Home", "/", true)]
    [InlineData(GiftView.Refunded, "The gift is cancelled", "Home", "/", true)]
    public void ASpentGift_SaysWhy_StandsFaded_AndHasNothingToActivate(GiftView view, string title, string key, string href, bool warns)
    {
        var cut = RenderGift(new FakeGifts { Sheet = new(view, Details()) }, SignedIn());

        Assert.Equal(title, cut.Find(".gr-title").TextContent);
        Assert.Equal([(key, href)], Keys(cut));
        Assert.NotEmpty(cut.FindAll(".gr-card.is-spent"));
        Assert.Equal(warns, cut.FindAll(".gr-eyebrow--warn").Count == 1);
        Assert.Empty(cut.FindAll(".gr-consent"));
        // Only the activation itself says the buyer was told: a gift opened again later does not.
        Assert.DoesNotContain("We told", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ARefusedPerson_IsSentToTheSpacesPage_AndTheGiftIsNotLost()
    {
        var cut = RenderGift(new FakeGifts { Sheet = new(GiftView.Blocked, Details()) }, SignedIn());

        Assert.Equal("Contact the space", cut.Find(".gr-title").TextContent);
        Assert.Contains("the contacts are on the space's page", cut.Find(".gr-lead").TextContent);
        Assert.Contains("not lost: it is valid until", cut.Find(".gr-lead").TextContent);
        Assert.Equal([("The space's page", "/s/breath"), ("Home", "/")], Keys(cut));
    }

    // D52-X39f — a suspended space: only «Home», and no promise of contacts.
    [Fact]
    public void ASuspendedSpace_OffersOnlyHome()
    {
        var cut = RenderGift(new FakeGifts { Sheet = new(GiftView.Blocked, Details(suspended: true)) }, SignedIn());

        Assert.DoesNotContain("contacts", cut.Find(".gr-lead").TextContent);
        Assert.Contains("not lost: it is valid until", cut.Find(".gr-lead").TextContent);
        Assert.Equal([("Home", "/")], Keys(cut));
    }

    [Fact]
    public void AMembershipOfASuspendedSpace_LeadsToNoClasses()
    {
        var cut = RenderGift(new FakeGifts { Sheet = new(GiftView.Mine, Details(suspended: true)) }, SignedIn());

        Assert.DoesNotContain("Book classes", cut.Find(".gr-lead").TextContent);
        Assert.Equal([("Home", "/")], Keys(cut));
    }

    [Fact]
    public void ACodeNoGiftHas_HasNoCard()
    {
        var cut = RenderGift(new FakeGifts { Sheet = GiftSheet.Unknown });

        Assert.Equal("There is no such gift", cut.Find(".gr-title").TextContent);
        Assert.Empty(cut.FindAll(".gift-card"));
        Assert.Equal([("Home", "/")], Keys(cut));
    }

    [Fact]
    public void AFailedPress_SaysNothingChanged_AndTriesAgain()
    {
        var gifts = new FakeGifts { Fail = true };
        var cut = RenderGift(gifts, SignedIn());

        cut.Find("button.gr-key").Click();

        Assert.Equal("Something went wrong", cut.Find(".gr-title").TextContent);
        Assert.Equal([("Try again", null)], Keys(cut));
        gifts.Fail = false;
        cut.Find("button.gr-key").Click();

        Assert.Equal(2, gifts.Presses.Count);
        Assert.Equal("The membership is yours", cut.Find(".gr-title").TextContent);
    }

    [Fact]
    public void ARefusedAddress_IsToldToWait_AndNothingIsLookedUp()
    {
        var gifts = new FakeGifts();

        var cut = RenderGift(gifts, http: new DefaultHttpContext(), permits: 1);

        Assert.Equal("Too many attempts", cut.Find(".gr-title").TextContent);
        Assert.Equal(0, gifts.Reads);
    }

    // #11604 — a navigation inside an open circuit has no request: it is counted against the circuit's address.
    [Fact]
    public void ANavigationInsideACircuit_FromARefusedAddress_IsToldToWait_AndNothingIsLookedUp()
    {
        var gifts = new FakeGifts();

        var cut = RenderGift(gifts, permits: 1, circuitSpent: true);

        Assert.Equal("Too many attempts", cut.Find(".gr-title").TextContent);
        Assert.Equal(0, gifts.Reads);
    }
}
