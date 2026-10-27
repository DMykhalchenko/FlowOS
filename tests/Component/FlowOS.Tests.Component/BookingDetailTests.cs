// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Booking;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #4344 — the host side of the same defect the student sheet had: «Скасувати» was gated on !IsCancelled
// alone, so it was offered on a booking whose class had long since happened, even though this sheet already
// renders that class's start in its own hero. The domain refused and the sheet reported it legibly, which is
// why this half was the milder one — but an operator still had to type a reason to be told no.
//
// The deliberate divergence from EventDetail is asserted here too: an UNKNOWN class start keeps the key.
public sealed class BookingDetailTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();

    private readonly FakeBookingAdminClient _client = new();

    private IRenderedComponent<BookingDetail> RenderDetail(
        DateTimeOffset? classStartUtc, string status = nameof(BookingStatus.Confirmed),
        Guid? clientId = null, bool venueless = false, Guid? rowTenant = null, PlatformActorId? viewer = null)
    {
        Services.AddScoped<IBookingAdminClient>(_ => _client);

        var booking = new TenantBookingView(
            Guid.NewGuid(), venueless ? null : clientId ?? Guid.NewGuid(), Guid.NewGuid(), "Дарія Коваль", "Ранкова Hatha",
            classStartUtc, status, DateTimeOffset.UtcNow.AddDays(-30),
            ClientActorId: venueless ? Guid.NewGuid() : null, TenantId: rowTenant);

        if (viewer is null)
        {
            return Render<BookingDetail>(p => p
                .Add(c => c.Booking, booking)
                .Add(c => c.TenantId, TenantGuid)
                .Add(c => c.ClassTitle, "Ранкова Hatha"));
        }

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, viewer.Value.Value.ToString())], "test"));
        return Render<CascadingValue<Task<AuthenticationState>>>(p => p
                .Add(c => c.Value, Task.FromResult(new AuthenticationState(user)))
                .AddChildContent<BookingDetail>(b => b
                    .Add(c => c.Booking, booking)
                    .Add(c => c.TenantId, TenantGuid)
                    .Add(c => c.ClassTitle, "Ранкова Hatha")))
            .FindComponent<BookingDetail>();
    }

    // #6721 — the sheet grammar (DetailSheet/spec.md): the hero names the client, the status is a badge, and a
    // terminal sheet keeps exactly one badge at full ink.
    [Fact]
    public void HeroNamesTheClient_StatusIsABadge()
    {
        var cut = RenderDetail(DateTimeOffset.UtcNow.AddDays(3), nameof(BookingStatus.Confirmed));

        Assert.Equal("Дарія Коваль", cut.Find(".bkd-hero-ctx").TextContent);
        Assert.Single(cut.FindAll(".bkd-badges .bkd-badge--ok"));
        Assert.Empty(cut.FindAll(".bkd-badge[role=status]"));
    }

    [Fact]
    public void RequestedBooking_IsAWaitingBadge()
    {
        var cut = RenderDetail(DateTimeOffset.UtcNow.AddDays(3), nameof(BookingStatus.Requested));

        Assert.Single(cut.FindAll(".bkd-badge--wait"));
    }

    [Fact]
    public void ConfirmedBookingOfAnEndedClass_TimeStateKeepsFullInk_StatusGoesGrey()
    {
        var cut = RenderDetail(DateTimeOffset.UtcNow.AddDays(-3), nameof(BookingStatus.Confirmed));

        Assert.Single(cut.FindAll(".bkd-badge--term"));
        Assert.Equal("status", cut.Find(".bkd-badge--term").GetAttribute("role"));
        Assert.Single(cut.FindAll(".bkd-badge--grey"));
    }

    [Fact]
    public void CancelledBooking_CancelledWinsWhateverTheClassDid()
    {
        var cut = RenderDetail(DateTimeOffset.UtcNow.AddDays(-3), nameof(BookingStatus.Cancelled));

        Assert.Single(cut.FindAll(".bkd-badge--term"));
        Assert.Empty(cut.FindAll(".bkd-badge[role=status]"));
        Assert.Empty(cut.FindAll(".bkd-badge--grey"));
    }

    private bool HasCancelKey()
    {
        var dock = Services.GetRequiredService<ShellDockState>();
        // «Cancel booking» (Booking.Cancel), NOT EventDetail's «Cancel» (Detail.Cancel) — two sheets, two
        // resource keys. Matching the wrong one made the positive control below fail, which is precisely
        // what a control is for: the three absence assertions would otherwise all have passed against a
        // label this helper could never find.
        return dock.Current?.Keys?.Any(k => k.Label == "Cancel booking") == true;
    }

    // The first case is the control: without it, every assertion below is satisfied by a sheet that renders
    // no dock keys at all, or by a fixture the component rejected for some unrelated reason.
    [Theory]
    [InlineData(72, true)]    // control — outside the 24h window, the key belongs there
    [InlineData(20, false)]   // inside the window: Booking.Cancel would refuse
    [InlineData(-48, false)]  // the class already happened — the reported shape
    public void CancelKey_FollowsTheCancellationWindow(int hoursFromNow, bool expectKey)
    {
        RenderDetail(DateTimeOffset.UtcNow.AddHours(hoursFromNow));

        Assert.Equal(expectKey, HasCancelKey());
    }

    // An unknown class start is NOT a closed window. Withholding the key here would remove a legitimate
    // operator action on evidence nobody has; Booking.Cancel still decides, and this sheet already renders
    // its refusal. Deliberately the opposite choice from EventDetail, where the refusal costs a typed reason
    // first — the asymmetry is the point, so it is asserted rather than left to a comment.
    [Fact]
    public void UnknownClassStart_KeepsTheKey_AndLetsTheDomainDecide()
    {
        RenderDetail(classStartUtc: null);

        Assert.True(HasCancelKey());
    }

    // Unchanged by #4344, asserted so the new gate cannot be read as the only reason the key ever hides.
    [Fact]
    public void CancelledBooking_HasNoKey_EvenWellInsideTheWindow()
    {
        RenderDetail(DateTimeOffset.UtcNow.AddHours(72), status: nameof(BookingStatus.Cancelled));

        Assert.False(HasCancelKey());
    }

    // #6294 Q2 / #6311 — a venue-less booking has no studio, so the key is never offered against the
    // caller's tenant and no studio window is ever asked for. It is offered instead to the OWNER of the
    // booking's slot, against that teacher's own window. The control is the first test in this class
    // (72h out, a studio booking, key present); the rows below differ from it only in having no studio.
    [Fact]
    public void VenuelessBooking_WithNoViewer_HasNoCancelKey_AndAsksNoStudioForAWindow()
    {
        RenderDetail(DateTimeOffset.UtcNow.AddHours(72), venueless: true);

        Assert.False(HasCancelKey());
        Assert.Empty(_client.WindowAskedFor);
    }

    [Fact]
    public void VenuelessBooking_OwnerViewer_OutsideTheirWindow_HasTheCancelKey()
    {
        var owner = PlatformActorId.New();
        _client.SlotOwner = owner;
        _client.VenuelessWindow = TimeSpan.FromHours(4);

        RenderDetail(DateTimeOffset.UtcNow.AddHours(72), venueless: true, viewer: owner);

        Assert.True(HasCancelKey());
        Assert.Empty(_client.WindowAskedFor);
    }

    // The window is the TEACHER's setting: the same 20h-out class is cancellable under a 4h window and not
    // under a 48h one, which is what tells "reads the teacher's window" from "any window at all".
    [Theory]
    [InlineData(4, true)]
    [InlineData(48, false)]
    public void VenuelessBooking_OwnerViewer_KeyFollowsTheTeachersWindow(int windowHours, bool expectKey)
    {
        var owner = PlatformActorId.New();
        _client.SlotOwner = owner;
        _client.VenuelessWindow = TimeSpan.FromHours(windowHours);

        RenderDetail(DateTimeOffset.UtcNow.AddHours(20), venueless: true, viewer: owner);

        Assert.Equal(expectKey, HasCancelKey());
    }

    // #7480 — a practitioner's class in a rented hall: the booking carries the hall's tenant but the student's own actor (no
    // client). The slot's OWNER cancels it, on their own window; the hall's studio has no authority over it, so the studio's
    // window is never asked and a viewer who does not own the slot gets no key.
    [Fact]
    public void RentedHallBooking_OwnerViewer_HasTheCancelKey_OnTheirOwnWindow()
    {
        var owner = PlatformActorId.New();
        _client.SlotOwner = owner;
        _client.VenuelessWindow = TimeSpan.FromHours(4);

        RenderDetail(new DateTimeOffset(2030, 1, 7, 10, 0, 0, TimeSpan.Zero), venueless: true, rowTenant: TenantGuid, viewer: owner);

        Assert.True(HasCancelKey());
        Assert.Empty(_client.WindowAskedFor);
    }

    [Fact]
    public void RentedHallBooking_ViewerWhoDoesNotOwnTheSlot_HasNoCancelKey()
    {
        _client.SlotOwner = PlatformActorId.New();

        RenderDetail(new DateTimeOffset(2030, 1, 7, 10, 0, 0, TimeSpan.Zero), venueless: true, rowTenant: TenantGuid, viewer: PlatformActorId.New());

        Assert.False(HasCancelKey());
        Assert.Empty(_client.WindowAskedFor);
    }

    [Fact]
    public void VenuelessBooking_ViewerWhoDoesNotOwnTheSlot_HasNoCancelKey()
    {
        _client.SlotOwner = PlatformActorId.New();

        RenderDetail(DateTimeOffset.UtcNow.AddHours(72), venueless: true, viewer: PlatformActorId.New());

        Assert.False(HasCancelKey());
    }

    // #6957 — the precedence rule, stated once (docs/ui/pages/settings/spec.md → «Заняття»): a class held in a studio
    // answers to the STUDIO's window, a class with no studio answers to its TEACHER's. Both windows are in play for the
    // same class start (12h out) and only the booking's shape differs: the studio's 24h window has closed, the
    // teacher's 2h one has not, so the key appearing or not says which window won.
    [Theory]
    [InlineData(false, false)] // in a studio → the studio's 24h window → closed
    [InlineData(true, true)]   // no studio → the teacher's 2h window → still open
    public void WhichWindowApplies_FollowsWhetherTheClassHasAStudio(bool venueless, bool expectKey)
    {
        var owner = PlatformActorId.New();
        _client.SlotOwner = owner;
        _client.VenuelessWindow = TimeSpan.FromHours(2);

        RenderDetail(DateTimeOffset.UtcNow.AddHours(12), venueless: venueless, viewer: owner);

        Assert.Equal(expectKey, HasCancelKey());
    }

    // #6294 — a Teacher-facet row names its own studio, which may not be the caller's. The window (and the
    // cancel) belong to THAT studio.
    [Fact]
    public void TeacherRow_AsksItsOwnStudioForTheWindow_NotTheCallersTenant()
    {
        var otherStudio = Guid.NewGuid();

        RenderDetail(DateTimeOffset.UtcNow.AddHours(72), rowTenant: otherStudio);

        Assert.True(HasCancelKey());
        Assert.Equal([otherStudio], _client.WindowAskedFor.Distinct());
    }

    // #6314 — the sheet rendered only its hero: the read model never carried the booking's own timeline, so
    // a cancelled booking could not say when or why. A system code is localized; typed text is verbatim.
    [Theory]
    [InlineData("client_request", "Client's request")]
    [InlineData("не встигаю з роботи", "не встигаю з роботи")]
    public void CancelledBooking_RendersWhenItWasCancelled_AndWhy(string reasonCode, string expectedReason)
    {
        var cancelledAt = DateTimeOffset.UtcNow.AddDays(-2);

        var cut = RenderContent(Booking(DateTimeOffset.UtcNow.AddDays(1), nameof(BookingStatus.Cancelled)) with
        {
            CancelledAtUtc = cancelledAt,
            CancellationReasonCode = reasonCode,
        });

        Assert.Contains("Cancelled", cut.Find("[data-testid=bkd-cancelled-at]").TextContent);
        Assert.Contains(expectedReason, cut.Find("[data-testid=bkd-cancel-reason]").TextContent);
    }

    // The control for the test above: a live booking renders neither row, so their presence there is the
    // cancellation's doing and not a row the sheet always draws.
    [Fact]
    public void ConfirmedBooking_HasNoCancellationRows()
    {
        var cut = RenderContent(Booking(DateTimeOffset.UtcNow.AddDays(1)));

        Assert.Empty(cut.FindAll("[data-testid=bkd-cancelled-at]"));
        Assert.Empty(cut.FindAll("[data-testid=bkd-cancel-reason]"));
    }

    [Fact]
    public void ClassRows_RenderHallInstructorPrice_AndOpenTheClass()
    {
        Guid? opened = null;
        var booking = Booking(DateTimeOffset.UtcNow.AddDays(1)) with
        {
            HallName = "Зал Сонце",
            InstructorDisplayName = "Олена Мирна",
            PriceKopecks = 0,
        };

        var cut = RenderContent(booking, onOpenClass: id => opened = id);

        Assert.Contains("Зал Сонце", cut.Markup);
        Assert.Contains("Олена Мирна", cut.Markup);
        Assert.Contains("Free", cut.Markup);
        cut.FindAll("button.bkd-row--link").Single(b => b.TextContent.Contains("Open class")).Click();
        Assert.Equal(booking.SlotId, opened);
    }

    [Fact]
    public void ClientRows_OnTheOwnStudio_LinkTheCard_AndTheContact()
    {
        var opened = false;

        var cut = RenderContent(Booking(DateTimeOffset.UtcNow.AddDays(1)), showClientCard: true, onOpenClient: () => opened = true);

        Assert.NotNull(cut.Find("a[href='tel:+380501112233']"));
        Assert.NotNull(cut.Find("a[href='mailto:daria@example.com']"));
        cut.FindAll("button.bkd-row--link").Single(b => b.TextContent.Contains("Дарія Коваль")).Click();
        Assert.True(opened);
    }

    // Another studio's client (the Teacher facet) — the name, never the studio's CRM contact or card.
    [Fact]
    public void ClientRows_WithoutTheClientCard_ShowTheNameOnly()
    {
        var cut = RenderContent(Booking(DateTimeOffset.UtcNow.AddDays(1)), showClientCard: false, onOpenClient: () => { });

        Assert.Contains("Дарія Коваль", cut.Markup);
        Assert.Empty(cut.FindAll("a[href^='tel:']"));
        Assert.Empty(cut.FindAll("a[href^='mailto:']"));
        Assert.DoesNotContain(cut.FindAll("button.bkd-row--link"), b => b.TextContent.Contains("Дарія Коваль"));
    }

    private static TenantBookingView Booking(DateTimeOffset classStartUtc, string status = nameof(BookingStatus.Confirmed))
    {
        var clientId = Guid.NewGuid();
        return new TenantBookingView(
            Guid.NewGuid(), clientId, Guid.NewGuid(), "Дарія Коваль", "Ранкова Hatha",
            classStartUtc, status, DateTimeOffset.UtcNow.AddDays(-3),
            ClassEndUtc: classStartUtc.AddMinutes(75), TenantId: TenantGuid,
            Client: new FlowOS.Modules.CRM.Application.Queries.ClientDto(
                clientId, "Дарія", "Коваль", "daria@example.com", "+380501112233", "Active",
                GdprConsentGiven: true, IsErased: false));
    }

    private IRenderedComponent<BookingDetail> RenderContent(
        TenantBookingView booking, bool showClientCard = false, Action<Guid>? onOpenClass = null, Action? onOpenClient = null)
    {
        Services.AddScoped<IBookingAdminClient>(_ => _client);

        return Render<BookingDetail>(p =>
        {
            p.Add(c => c.Booking, booking)
             .Add(c => c.TenantId, TenantGuid)
             .Add(c => c.ClassTitle, "Ранкова Hatha")
             .Add(c => c.ShowClientCard, showClientCard);
            if (onOpenClass is not null) p.Add(c => c.OnOpenClass, onOpenClass);
            if (onOpenClient is not null) p.Add(c => c.OnOpenClient, onOpenClient);
        });
    }

    private sealed class FakeBookingAdminClient : IBookingAdminClient
    {
        public List<Guid> WindowAskedFor { get; } = [];

        // #6311 — who owns the venue-less slot, and that owner's window. The fake answers as the real
        // client does: IsSlotOwner only for the owner.
        public PlatformActorId? SlotOwner { get; set; }
        public TimeSpan VenuelessWindow { get; set; } = TimeSpan.FromHours(4);

        public Task<VenuelessCancelEligibility> GetVenuelessCancelEligibilityAsync(PlatformActorId actorId, Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult(SlotOwner == actorId
                ? new VenuelessCancelEligibility(true, VenuelessWindow)
                : new VenuelessCancelEligibility(false, TimeSpan.Zero));

        public Task CancelVenuelessBookingAsync(PlatformActorId actorId, Guid bookingId, Guid slotId, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        // #5621 — the studio's own setting, asked asynchronously now (BookingDetail.OnParametersSetAsync
        // loads it once per render). Kept at 24h so this suite's existing boundary cases are unchanged.
        public Task<TimeSpan> GetCancellationWindowAsync(TenantId tenantId, CancellationToken cancellationToken)
        {
            WindowAskedFor.Add(tenantId.Value);
            return Task.FromResult(TimeSpan.FromHours(24));
        }

        public Task<IReadOnlyList<TenantBookingView>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<FlowOS.Web.Booking.TenantBookingView>> GetForTeacherInWindowAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId teacherActorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<BookingDto> CancelBookingWithReasonAsync(TenantId tenantId, Guid bookingId, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PagedResult<BookingDto>> GetClientBookingsAsync(TenantId tenantId, Guid clientId, int page, int pageSize, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<BookingDto> CreateBookingAsync(TenantId tenantId, Guid clientId, Guid slotId, int slotCapacity, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClassAvailabilityDto?> GetSlotAvailabilityAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<BookingDto>> GetSlotBookingsAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
