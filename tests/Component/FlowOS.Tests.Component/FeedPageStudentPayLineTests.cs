// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Notifications.ActionItems;
using FlowOS.Web;
using FlowOS.Web.Security;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #8150, board Statuses: the student's own row of a booking that still awaits payment says «Оплатіть до 09:00 · 350 ₴» on the alert line, beside the row's own pending ₴ and
// «записано». Only while the class row is on, only for a class still to come, and only when something is owed.
public sealed class FeedPageStudentPayLineTests : FlowOSTestContext
{
    public FeedPageStudentPayLineTests()
    {
        var feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();
    }

    [Fact]
    public void AStudentsUnpaidBooking_SaysWhatIsOwedAndByWhen_OnItsAlertLine()
    {
        var cut = RenderStudentFeed(Item(BookingPaymentMark.AwaitingPayment, dueKopecks: 35_000, payBy: DateTimeOffset.UtcNow.AddHours(5)));

        var line = cut.Find(".cr .cr-al").TextContent;

        Assert.StartsWith("Pay by ", line);
        Assert.EndsWith("· 350 ₴", line);
    }

    // #11449 (F4) — «Потребує дії» is ordered by the deadline, the student's own unpaid booking included: a payment due tomorrow stands above a stored reminder due next week,
    // not after it (spec NeedsActionBlock: «no special case for any type»).
    [Fact]
    public void AnOwnUnpaidBooking_DueSooner_StandsAboveAStoredRowDueLater()
    {
        var booking = Item(BookingPaymentMark.AwaitingPayment, dueKopecks: 35_000, payBy: null);
        booking = booking with { PayBy = booking.StartUtc.AddHours(-2) };
        var later = new ActionItemRow(
            new FlowOS.Modules.Notifications.Application.Queries.ActionItemDto(
                Guid.NewGuid(), FlowOS.Modules.Notifications.Domain.ActionItems.ActionItemType.PaymentAwaiting, FlowOS.Modules.Notifications.Domain.ActionItems.ActionItemSubjectKind.Booking,
                Guid.NewGuid(), booking.StartUtc.AddDays(9), booking.StartUtc, booking.StartUtc.AddDays(10),
                FlowOS.Modules.Notifications.Domain.ActionItems.ActionItemStatus.Open, null, ForSpace: false, TenantId: null),
            "Later reminder", Guid.NewGuid());

        var cut = RenderStudentFeed(booking, storedRows: [later]);

        cut.WaitForAssertion(() => Assert.Contains("Later reminder", cut.Markup));
        Assert.True(cut.Markup.IndexOf("Mat Pilates", StringComparison.Ordinal) < cut.Markup.IndexOf("Later reminder", StringComparison.Ordinal));
    }

    [Fact]
    public void WithNoDeadline_ItSaysOnlyTheSum()
    {
        var cut = RenderStudentFeed(Item(BookingPaymentMark.AwaitingPayment, dueKopecks: 35_000, payBy: null));

        Assert.Equal("Pay · 350 ₴", cut.Find(".cr .cr-al").TextContent.Trim());
    }

    [Fact]
    public void APaidBooking_HasNoPayLine()
    {
        var cut = RenderStudentFeed(Item(BookingPaymentMark.Paid, dueKopecks: null, payBy: null));

        Assert.NotEmpty(cut.FindAll(".cr"));
        Assert.Empty(cut.FindAll(".cr .cr-al"));
    }

    // #8147: a class the person WAITS for is their own row in «Актуальне» — state «у черзі · N», no booking, no payment line.
    [Fact]
    public void AClassThePersonWaitsFor_ShowsInQueueAndThePlace_OnTheStudentsFeed()
    {
        var item = Item(BookingPaymentMark.None, dueKopecks: null, payBy: null) with { BookingId = null, QueuePlace = 2 };
        var cut = RenderStudentFeed(item);

        Assert.Equal("in queue · 2", cut.Find(".cr .cr-s").TextContent.Trim());
        Assert.Empty(cut.FindAll(".cr .cr-al"));
    }

    // #8215 (owner, registry 13): while an own booking is unpaid «Потребує дії» lists it — «₴ · час · назва · сума» — instead of saying nothing waits; paid, it is gone.
    [Fact]
    public void AnUnpaidOwnBooking_IsARowOfNeedsAction_WithTheSumInThePill()
    {
        var cut = RenderStudentFeed(Item(BookingPaymentMark.AwaitingPayment, dueKopecks: 35_000, payBy: null));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".na-row")));
        Assert.Equal("1", cut.Find(".na-title .na-count").TextContent.Trim());
        Assert.Equal("Mat Pilates", cut.Find(".na-name").TextContent);
        Assert.Equal("350 ₴", cut.Find(".na-pill").TextContent.Trim());
        Assert.Equal("PaymentAwaiting", cut.Find(".na-row").GetAttribute("data-action-type"));
        Assert.Empty(cut.FindAll(".na-empty"));
    }

    [Fact]
    public void APaidBooking_HasNoNeedsActionRow_TheBlockSaysNothingWaits()
    {
        var cut = RenderStudentFeed(Item(BookingPaymentMark.Paid, dueKopecks: null, payBy: null));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".na-empty")));
        Assert.Empty(cut.FindAll(".na-row"));
    }

    // #13902 (D15-W5, board SwipeStudent): the alert line «Оплатіть до …» is text, so an unpaid row still swipes to «Оплатити · Скасувати запис».
    [Fact]
    public void AnUnpaidBooking_SwipesToPayAndCancel_ThoughItsAlertLineSaysWhatIsOwed()
    {
        var cut = RenderStudentFeed(Item(BookingPaymentMark.AwaitingPayment, dueKopecks: 35_000, payBy: null));

        Assert.NotEmpty(cut.FindAll(".cr .cr-al"));
        Assert.Equal(["Pay", "Cancel booking"], SwipeKeys(cut));
    }

    [Fact]
    public void ABookingPaidAtThePlace_SwipesToCancelOnly()
    {
        var cut = RenderStudentFeed(Item(BookingPaymentMark.AwaitingPayment, dueKopecks: 35_000, payBy: null) with { OnSiteOnly = true });

        Assert.Equal(["Cancel booking"], SwipeKeys(cut));
    }

    [Fact]
    public void APaidBooking_SwipesToCancelOnly()
    {
        var cut = RenderStudentFeed(Item(BookingPaymentMark.Paid, dueKopecks: null, payBy: null));

        Assert.Equal(["Cancel booking"], SwipeKeys(cut));
    }

    private static IEnumerable<string> SwipeKeys(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) =>
        cut.FindAll(".fd-item .fsr-key").Select(k => k.TextContent.Trim());

    private static FeedEventItemDto Item(BookingPaymentMark mark, long? dueKopecks, DateTimeOffset? payBy) => new(
        SlotId: Guid.NewGuid(), Title: "Mat Pilates", StartUtc: DateTimeOffset.UtcNow.AddDays(1), EndUtc: DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
        StudioName: "Studio", InstructorDisplayName: "Катерина Лис", BookingId: Guid.NewGuid(), PaymentMark: mark, DueKopecks: dueKopecks, PayBy: payBy);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderStudentFeed(
        FeedEventItemDto item, IReadOnlyList<ActionItemRow>? storedRows = null)
    {
        Services.AddScoped<IActiveFeedStore>(_ => new OneItemStore(item));
        Services.AddSingleton<IFeedAssistProvider>(new NullAssist());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.AddSingleton<IActionItemsClient>(new NoActionItems(storedRows ?? []));

        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/feed?group={FeedGroupPolicy.ActualId}");

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fd-item")));
        return cut;
    }

    private sealed class NoActionItems(IReadOnlyList<ActionItemRow> open) : IActionItemsClient
    {
        public Task<IReadOnlyList<FlowOS.Web.Notifications.ActionItems.ActionItemRow>> GetClosedAsync(Guid actorId, int take, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.Notifications.ActionItems.ActionItemRow>>([]);
        public Task<IReadOnlyList<ActionItemRow>> GetOpenAsync(Guid actorId, CancellationToken cancellationToken) => Task.FromResult(open);
        public Task<bool> DismissAsync(Guid actorId, Guid itemId, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private sealed class OneItemStore(FeedEventItemDto item) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId) => Load;

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles) => Load;

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles) =>
            Task.FromResult<IReadOnlyList<FeedGroup>>([new FeedGroup(FeedGroupPolicy.ActualId, "Feed.GroupActual", false, FeedRole.Student, Load)]);

        private Task<IReadOnlyList<IEventFeedItem>> Load(DateTimeOffset from, DateTimeOffset to) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([item]);
    }

    private sealed class NullAssist : IFeedAssistProvider
    {
        public FeedAssistSet? GetAssist(FeedRole role, string feedGroupId, FeedAssistContext context, FeedEmptyReason reason = FeedEmptyReason.Unknown) => null;
    }

    private sealed class NullStudentClient : IStudentClient
    {
        public Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken) => Task.FromResult<StudentProfileDto?>(null);
        public Task<StudentProfileDto> SetDisciplinePreferencesAsync(PlatformActorId actorId, string displayName, IReadOnlyList<string> disciplines, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<StudentProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<StudentProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<StudentFeedItemDto>>([]);
    }
}
