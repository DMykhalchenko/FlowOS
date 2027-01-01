using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Components.Pages.Account;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Web.Memberships;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using NSubstitute;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #5448 — a visitor two taps from a booking meets the wall and must still be told what they are signing in
// to DO. The presence assertion alone would pass for a page that printed the line unconditionally, so every
// test here shares ONE instrument (`.auth-context`) and the absence cases differ from the positive one in
// exactly one thing each: the returnUrl's shape, or whether the slot resolves. That is what separates
// "the line is driven by the booking" from "the line is always there" and from "the selector matches
// nothing anywhere" — the failure modes a shape-matching suite cannot tell apart.
public sealed class SignInBookingContextTests : FlowOSTestContext
{
    private static readonly Guid SlotId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly TenantId Tenant = TenantId.New();

    private IRenderedComponent<SignInPage> RenderDoor(string query, PublicSlotLookup lookup)
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        Services.AddSingleton<IPublicScheduleClient>(new FixedSlotScheduleClient(lookup));

        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"http://localhost/account/sign-in{query}");

        return Render<SignInPage>();
    }

    // The class starts at a fixed instant so the rendered time is asserted rather than merely "non-empty":
    // a line that named the SERVER's hour instead of the studio's would still be a non-empty string (#3058).
    private static PublicSlotLookup BookableSlot() => new(
        new PublicSlotDetail(
            SlotId,
            "Ранкова йога",
            new DateTimeOffset(2026, 9, 11, 16, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 9, 11, 17, 0, 0, TimeSpan.Zero),
            Capacity: 10,
            Available: 7,
            StudioName: "Prana Lviv",
            TenantId: Tenant,
            Owner: SlotOwner.Studio(Tenant),
            PriceKopecks: 35000),
        AlreadyStarted: false);

    [Fact]
    public void ABookingReturnUrlMakesTheDoorNameTheClassItsTimeAndTheStudio()
    {
        var cut = RenderDoor($"?returnUrl=%2Fs%2Fprana-lviv%2Fbook%2F{SlotId}", BookableSlot());

        var line = cut.Find(".auth-context").TextContent;
        Assert.Contains("Ранкова йога", line);
        Assert.Contains("Prana Lviv", line);
        // 16:00Z is 19:00 in Europe/Kyiv, the zone StudioTime renders in.
        Assert.Contains("19:00", line);
    }

    // The one fact the line must NOT carry, and the reason it holds a pre-formatted record rather than the
    // slot DTO: the card on the booking page shows a price and a seat count, and repeating them here would
    // put a number that goes stale while the person reads it on a page they may sit on for a minute.
    [Fact]
    public void TheLineNamesNeitherThePriceNorTheSeatsLeft()
    {
        var cut = RenderDoor($"?returnUrl=%2Fs%2Fprana-lviv%2Fbook%2F{SlotId}", BookableSlot());

        var line = cut.Find(".auth-context").TextContent;
        // The fixture's price (35000 kopecks -> 350), capacity (10) and seats left (7) are each a digit
        // string that appears nowhere in a truthful rendering of «11 вересня, 19:00».
        Assert.DoesNotContain("350", line);
        Assert.DoesNotContain("10", line);
        Assert.DoesNotContain("7", line);
    }

    // The control for every assertion above: same page, same lookup, and the ONLY difference is a returnUrl
    // that is not the booking route. A door that printed the line unconditionally fails here.
    [Fact]
    public void AnUnrelatedReturnUrlRendersNoContextLine()
    {
        var cut = RenderDoor("?returnUrl=%2Fme%2Ffeed", BookableSlot());

        Assert.Empty(cut.FindAll(".auth-context"));
    }

    [Fact]
    public void NoReturnUrlRendersNoContextLine()
    {
        var cut = RenderDoor(string.Empty, BookableSlot());

        Assert.Empty(cut.FindAll(".auth-context"));
    }

    // A booking-SHAPED returnUrl whose slot resolves to nothing — a wrong slug, a deleted or cancelled slot,
    // a class that has already started; GetSlotDetailAsync answers all of them with a null Detail. The shape
    // is identical to the positive case, so this isolates "the lookup answered" from "the url parsed".
    [Fact]
    public void ABookingReturnUrlThatResolvesToNothingRendersNoContextLine()
    {
        var cut = RenderDoor(
            $"?returnUrl=%2Fs%2Fprana-lviv%2Fbook%2F{SlotId}",
            new PublicSlotLookup(null, AlreadyStarted: false));

        Assert.Empty(cut.FindAll(".auth-context"));
    }

    // The door is still the door: adding the line must not cost the phone field or the confirm key.
    [Fact]
    public void TheDoorItselfIsUnchangedUnderTheLine()
    {
        var cut = RenderDoor($"?returnUrl=%2Fs%2Fprana-lviv%2Fbook%2F{SlotId}", BookableSlot());

        Assert.NotNull(cut.Find("input[type=tel]"));
        // DEC-152 — SMS is the door's default primary branch (the suite renders with the context's
        // default ISmsChannelAvailability, configured true); the booking-context line above the field
        // changes nothing about which channel the confirm key leads with.
        Assert.Equal("/account/sign-in/phone", cut.Find("form#af").GetAttribute("action"));
        Assert.Equal($"/s/prana-lviv/book/{SlotId}", cut.Find("form#af input[name=ReturnUrl]").GetAttribute("value"));
    }

    // The mockup bolds the class title, quotes included: it is the one word the visitor came for. Asserted
    // on the <b> rather than on the sentence, because the sentence already passes above — what is untested
    // otherwise is whether the emphasis the canon prescribes reaches the page at all.
    [Fact]
    public void TheClassTitleCarriesTheEmphasisTheCanonPrescribes()
    {
        var cut = RenderDoor($"?returnUrl=%2Fs%2Fprana-lviv%2Fbook%2F{SlotId}", BookableSlot());

        // The suite renders under the neutral resource, so the quotes asserted here are its “ ” — the
        // uk resource carries « » for the same key, which is the point of localizing the quotes at all.
        Assert.Equal("\u201CРанкова йога\u201D", cut.Find(".auth-context b").TextContent);
    }

    // A decorative line must never be able to take the door down. AccountLayout carries no ErrorBoundary,
    // so an unguarded throw out of the slot lookup — a pool timeout, a DB blip — would fault the circuit and
    // with it every branch on this page, including the OAuth ones that need no database at all.
    [Fact]
    public void ALookupThatThrowsLeavesTheDoorStandingWithoutTheLine()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        Services.AddSingleton<IPublicScheduleClient>(new ThrowingScheduleClient());

        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"http://localhost/account/sign-in?returnUrl=%2Fs%2Fprana-lviv%2Fbook%2F{SlotId}");

        var cut = Render<SignInPage>();

        Assert.Empty(cut.FindAll(".auth-context"));
        Assert.NotNull(cut.Find("input[type=tel]"));
    }

    // #13725 (D52-K30, boards WelcomePlan, DeskSignInPlan) — the same line for a guest who pressed the price of a plan.
    private static readonly Guid PlanId = Guid.Parse("99999999-2222-3333-4444-555555555555");

    private IRenderedComponent<SignInPage> RenderPlanDoor(string query, bool open = true, bool active = true)
    {
        var plan = new MembershipPlanDto(PlanId, "Абонемент на 8 занять", 8, false, 60, 160000, active);
        var purchases = Substitute.For<IMembershipPurchaseClient>();
        purchases.GetPurchaseContextAsync("prana-lviv", PlanId, null, Arg.Any<CancellationToken>())
            .Returns(new StorefrontPurchaseContext(Tenant, "Prana Lviv", plan, open, null));
        Services.AddSingleton(purchases);
        return RenderDoor(query, new PublicSlotLookup(null, AlreadyStarted: false));
    }

    [Theory]
    [InlineData("", "Увійдіть, щоб купити «Абонемент на 8 занять»")]
    [InlineData("%3Fgift%3D1", "Увійдіть, щоб подарувати «Абонемент на 8 занять»")]
    public void APlansReturnUrl_NamesThePlanItsPriceAndTheSpace(string gift, string sentence)
    {
        using var uk = UiCultureScope.Use("uk");

        var lines = RenderPlanDoor($"?returnUrl=%2Fs%2Fprana-lviv%2Fbuy%2F{PlanId}{gift}").FindAll(".auth-context");

        // Two copies: above the keys of the phone's choice, and at the top of the card. CSS shows one.
        Assert.Equal(2, lines.Count);
        Assert.All(lines, line =>
        {
            Assert.StartsWith(sentence, line.TextContent.Trim(), StringComparison.Ordinal);
            Assert.Contains(PublicPriceDisplay.Format(160000), line.TextContent, StringComparison.Ordinal);
            Assert.EndsWith("Prana Lviv", line.TextContent.Trim(), StringComparison.Ordinal);
        });
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void APlanThatCannotBeBought_LeavesTheDoorSilent(bool open, bool active)
        => Assert.Empty(RenderPlanDoor($"?returnUrl=%2Fs%2Fprana-lviv%2Fbuy%2F{PlanId}", open, active).FindAll(".auth-context"));

    [Fact]
    public void AFailedPlanLookup_DoesNotTakeTheDoorDown()
    {
        var purchases = Substitute.For<IMembershipPurchaseClient>();
        purchases.GetPurchaseContextAsync(default!, default, default, default).ReturnsForAnyArgs<StorefrontPurchaseContext?>(_ => throw new InvalidOperationException("the database is unreachable"));
        Services.AddSingleton(purchases);

        var cut = RenderDoor($"?returnUrl=%2Fs%2Fprana-lviv%2Fbuy%2F{PlanId}", new PublicSlotLookup(null, AlreadyStarted: false));

        Assert.Empty(cut.FindAll(".auth-context"));
        Assert.NotNull(cut.Find("#af"));
    }

    private sealed class ThrowingScheduleClient : IPublicScheduleClient
    {
        public Task<FlowOS.Web.Scheduling.CatalogSchedule> GetCatalogScheduleAsync(FlowOS.Web.Scheduling.CatalogScheduleRequest request, CancellationToken cancellationToken)
            => Task.FromResult(new FlowOS.Web.Scheduling.CatalogSchedule(new Dictionary<Guid, FlowOS.Web.Scheduling.CatalogSubjectSchedule>(), new Dictionary<Guid, FlowOS.Web.Scheduling.CatalogSubjectSchedule>()));

        public Task<(string? StudioName, IReadOnlyList<AvailableSlotDto> Slots)> GetPublicClassesAsync(
            string tenantSlug, CancellationToken cancellationToken)
            => Task.FromResult<(string?, IReadOnlyList<AvailableSlotDto>)>((null, []));

        public Task<IReadOnlyList<PublicPractitionerSessionDto>> GetUpcomingClassesByInstructorAsync(
            Guid instructorActorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PublicPractitionerSessionDto>>([]);

        public Task<(string? StudioName, IReadOnlyList<PublicClassSlot> Slots, TrialClassPolicyResult Trial)> GetPublicCalendarAsync(
            string tenantSlug, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<(string?, IReadOnlyList<PublicClassSlot>, TrialClassPolicyResult)>((null, [], TrialClassPolicyResult.Disabled));

        public Task<PublicSlotLookup> GetSlotDetailAsync(string tenantSlug, Guid slotId, CancellationToken cancellationToken)
            => throw new InvalidOperationException("the database is unreachable");

        public Task<StudioNapProfile?> GetStudioNapProfileAsync(
            string tenantSlug, CancellationToken cancellationToken)
            => Task.FromResult<StudioNapProfile?>(null);

        public Task<string?> GetStudioFeedSubscribeUrlAsync(
            string tenantSlug, string webhookBaseUrl, CancellationToken cancellationToken)
            => Task.FromResult<string?>(null);
    }

    private sealed class FixedSlotScheduleClient(PublicSlotLookup lookup) : IPublicScheduleClient
    {
        public Task<FlowOS.Web.Scheduling.CatalogSchedule> GetCatalogScheduleAsync(FlowOS.Web.Scheduling.CatalogScheduleRequest request, CancellationToken cancellationToken)
            => Task.FromResult(new FlowOS.Web.Scheduling.CatalogSchedule(new Dictionary<Guid, FlowOS.Web.Scheduling.CatalogSubjectSchedule>(), new Dictionary<Guid, FlowOS.Web.Scheduling.CatalogSubjectSchedule>()));

        public Task<(string? StudioName, IReadOnlyList<AvailableSlotDto> Slots)> GetPublicClassesAsync(
            string tenantSlug, CancellationToken cancellationToken)
            => Task.FromResult<(string?, IReadOnlyList<AvailableSlotDto>)>((null, []));

        public Task<IReadOnlyList<PublicPractitionerSessionDto>> GetUpcomingClassesByInstructorAsync(
            Guid instructorActorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PublicPractitionerSessionDto>>([]);

        public Task<(string? StudioName, IReadOnlyList<PublicClassSlot> Slots, TrialClassPolicyResult Trial)> GetPublicCalendarAsync(
            string tenantSlug, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<(string?, IReadOnlyList<PublicClassSlot>, TrialClassPolicyResult)>((null, [], TrialClassPolicyResult.Disabled));

        // Answers for the booking slug only, so a page that looked the slot up under some other tenant —
        // or never parsed the url at all — gets the empty lookup and renders no line.
        public Task<PublicSlotLookup> GetSlotDetailAsync(string tenantSlug, Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult(tenantSlug == "prana-lviv" && slotId == SlotId
                ? lookup
                : new PublicSlotLookup(null, AlreadyStarted: false));

        public Task<StudioNapProfile?> GetStudioNapProfileAsync(
            string tenantSlug, CancellationToken cancellationToken)
            => Task.FromResult<StudioNapProfile?>(null);

        public Task<string?> GetStudioFeedSubscribeUrlAsync(
            string tenantSlug, string webhookBaseUrl, CancellationToken cancellationToken)
            => Task.FromResult<string?>(null);
    }
}
