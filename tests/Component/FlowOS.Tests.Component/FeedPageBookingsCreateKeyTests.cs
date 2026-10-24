// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web;
using FlowOS.Web.Booking;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Component;

// #6294 — «Бронювання»'s create key books into the VIEWER's studio (/admin/bookings/new). On Teacher the
// cell lists the teacher's classes across studios and venue-less ones, so the key would point somewhere
// the rows are not: it is Host-only. The Host case is the control — without it, "no key on Teacher" is
// satisfied by a cell that never rendered its create row for anyone.
public sealed class FeedPageBookingsCreateKeyTests : FlowOSTestContext
{
    public FeedPageBookingsCreateKeyTests()
    {
        var feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();
    }

    [Fact]
    public void Host_SeesTheNewBookingKey()
    {
        var cut = RenderFeedAs(AppFacet.Host, FlowOSRoles.Host, withTenant: true);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fd-ct .fd-item")));
        Assert.Equal("/admin/bookings/new", Assert.Single(cut.FindAll(".fd-ct a.asr")).GetAttribute("href"));
    }

    [Fact]
    public void Teacher_HasNoNewBookingKey_ButStillSeesTheRows()
    {
        var cut = RenderFeedAs(AppFacet.Teacher, FlowOSRoles.Teacher, withTenant: false);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fd-ct .fd-item")));
        Assert.Empty(cut.FindAll(".fd-ct .asr"));
    }

    // #6345 — a host's booking notification stores `?item=<booking id>`, so its card opens the booking it
    // is about rather than leaving the host to find it in the list. The control is the bare link: the same
    // cell with no `?item=` opens nothing, so the assertion cannot pass on a cell that opens a row anyway.
    [Fact]
    public void Host_ItemLink_OpensThatBooking()
    {
        var cut = RenderFeedAs(AppFacet.Host, FlowOSRoles.Host, withTenant: true, item: BookingsOnlyFeedStore.BookingId);

        cut.WaitForAssertion(() => Assert.Equal(
            BookingsOnlyFeedStore.BookingId,
            Assert.Single(cut.FindComponents<BookingDetail>()).Instance.Booking.BookingId));
    }

    // #6349 — the link opens the booking exactly as a tap does, so the notifications about it are read too:
    // the bell card read only itself, and an email CTA read nothing. The control is the bare link, which
    // opens no row and so must mark none.
    [Fact]
    public void Host_ItemLink_MarksTheNotificationsAboutThatBookingRead()
    {
        var readState = new RecordingFeedReadState();
        Services.AddScoped<IFeedReadState>(_ => readState);

        var cut = RenderFeedAs(AppFacet.Host, FlowOSRoles.Host, withTenant: true, item: BookingsOnlyFeedStore.BookingId);

        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<BookingDetail>()));
        cut.WaitForAssertion(() => Assert.Equal([BookingsOnlyFeedStore.BookingId], readState.MarkedRows));
    }

    [Fact]
    public void Host_WithoutAnItemLink_MarksNothingRead()
    {
        var readState = new RecordingFeedReadState();
        Services.AddScoped<IFeedReadState>(_ => readState);

        var cut = RenderFeedAs(AppFacet.Host, FlowOSRoles.Host, withTenant: true);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fd-ct .fd-item")));
        Assert.Empty(readState.MarkedRows);
    }

    [Fact]
    public void Host_WithoutAnItemLink_OpensNoBooking()
    {
        var cut = RenderFeedAs(AppFacet.Host, FlowOSRoles.Host, withTenant: true);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fd-ct .fd-item")));
        Assert.Empty(cut.FindComponents<BookingDetail>());
    }

    // #6388 — a period that empties «Бронювання» names itself (page-canon §6 → *A narrowing names itself*);
    // before, the cell rendered an empty list and said nothing. The booking's class is tomorrow, so «Сьогодні»
    // empties it and «Усе» brings it back.
    [Fact]
    public async Task NarrowedPeriod_ThatEmptiesBookings_ShowsPeriodFilteredEmpty_WhoseAllRestoresTheRow()
    {
        var cut = RenderFeedAs(AppFacet.Host, FlowOSRoles.Host, withTenant: true);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fd-ct .fd-item")));

        await cut.PickAsync("period", 0); // «Сьогодні»

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".fd-ct .fd-item")));
        Assert.Equal("Nothing in this period.", cut.Find(".fd-ct .fd-empty-msg").TextContent.Trim());

        await cut.InvokeAsync(() => cut.Find(".fd-ct .fd-empty-action").Click());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fd-ct .fd-item")));
    }

    // #6647 — an EMPTY «Бронювання» on Teacher offers the create-class cards «Розклад» does, since the
    // Host-only create row above leaves a teacher no next move. A tenant holder makes the studio /
    // no-studio choice inside the form, so gets the studio card only; a tenant-less teacher the
    // venue-less one. The Host case is the control: it keeps its own row and gets no cards.
    [Fact]
    public void Teacher_WithTenant_EmptyBookings_OffersTheStudioCreateClassCard()
    {
        var cut = RenderFeedAs(AppFacet.Teacher, FlowOSRoles.Teacher, withTenant: true, empty: true);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fd-ct .fd-empty")));
        Assert.Equal("/admin/schedule/new", Assert.Single(cut.FindAll(".fd-ct .fa a.asr")).GetAttribute("href"));
    }

    [Fact]
    public void Teacher_WithoutTenant_EmptyBookings_OffersTheVenuelessCreateClassCard()
    {
        var cut = RenderFeedAs(AppFacet.Teacher, FlowOSRoles.Teacher, withTenant: false, empty: true);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fd-ct .fd-empty")));
        Assert.Equal("/practitioner/events/new", Assert.Single(cut.FindAll(".fd-ct .fa a.asr")).GetAttribute("href"));
    }

    [Fact]
    public void Host_EmptyBookings_KeepsItsOwnCreateRow_AndGetsNoAssistCards()
    {
        var cut = RenderFeedAs(AppFacet.Host, FlowOSRoles.Host, withTenant: true, empty: true);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fd-ct .fd-empty")));
        Assert.Equal("/admin/bookings/new", Assert.Single(cut.FindAll(".fd-ct a.asr")).GetAttribute("href"));
        Assert.Empty(cut.FindAll(".fd-ct .fa"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeedAs(
        AppFacet facet, string role, bool withTenant, Guid? item = null, bool empty = false)
    {
        Services.AddScoped<IActiveFeedStore>(_ => new BookingsOnlyFeedStore(empty));
        Services.AddSingleton<IFeedAssistProvider>(empty ? new RoleBasedFeedAssistProvider() : new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.AddScoped(_ => Substitute.For<IBookingAdminClient>());
        Services.GetRequiredService<ActiveFacetState>().SetFacet(facet);

        List<Claim> claims =
        [
            new(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new(ClaimTypes.Role, role),
        ];
        if (withTenant) claims.Add(new Claim(FlowClaimTypes.TenantIdSnakeCase, Guid.NewGuid().ToString()));

        var url = $"/me/feed?group={FeedGroupPolicy.BookingsId}" + (item is { } id ? $"&item={id}" : "");
        Services.GetRequiredService<NavigationManager>().NavigateTo(url);

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(claims, "test")))))
            .AddChildContent<FeedPage>());
    }

    private sealed class BookingsOnlyFeedStore(bool empty = false) : IActiveFeedStore
    {
        public static readonly Guid BookingId = Guid.NewGuid();

        private static readonly IEventFeedItem Row = new BookingFeedItem(
            new TenantBookingView(BookingId, null, Guid.NewGuid(), "Марко Бондар", "Йога у парку",
                // 36h, not 24: "now + 1 day" is still the studio's today on the night the clocks change.
                DateTimeOffset.UtcNow.AddHours(36), "Confirmed", DateTimeOffset.UtcNow.AddDays(-1)),
            "Марко Бондар · Confirmed", "Йога у парку");

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
                new(FeedGroupPolicy.BookingsId, "Feed.GroupBookings", AllowsCreate: false, FeedRole.Bookings,
                    (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>(empty ? [] : [Row])),
            ]);
    }

    private sealed class RecordingFeedReadState : IFeedReadState
    {
        public List<Guid> MarkedRows { get; } = [];

        public Task<IReadOnlyDictionary<string, int?>> GetCountsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> cellIds, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyDictionary<string, int?>>(new Dictionary<string, int?>());

        public Task<bool> MarkCellReadAsync(PlatformActorId actorId, TenantId? tenantId, string cellId, CancellationToken cancellationToken)
            => Task.FromResult(false);

        public Task<bool> MarkRowReadAsync(PlatformActorId actorId, Guid rowId, CancellationToken cancellationToken)
        {
            MarkedRows.Add(rowId);
            return Task.FromResult(true);
        }
    }

    private sealed class NullFeedAssistProvider : IFeedAssistProvider
    {
        public FeedAssistSet? GetAssist(FeedRole role, string feedGroupId, FeedAssistContext context, FeedEmptyReason reason = FeedEmptyReason.Unknown) => null;
    }

    private sealed class NullStudentClient : IStudentClient
    {
        public Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<StudentProfileDto?>(null);
        public Task<StudentProfileDto> SetDisciplinePreferencesAsync(PlatformActorId actorId, string displayName, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<StudentProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<StudentProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<StudentProfileDto> SetTeacherContactDisclosureAsync(PlatformActorId actorId, TeacherContactDisclosureKind kind, string? rawValue, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudentFeedItemDto>>([]);
    }
}
