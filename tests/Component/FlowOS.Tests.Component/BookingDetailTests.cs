// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Booking;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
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
        Guid? clientId = null, bool venueless = false, Guid? rowTenant = null)
    {
        Services.AddScoped<IBookingAdminClient>(_ => _client);

        var booking = new TenantBookingView(
            Guid.NewGuid(), venueless ? null : clientId ?? Guid.NewGuid(), Guid.NewGuid(), "Дарія Коваль", "Ранкова Hatha",
            classStartUtc, status, DateTimeOffset.UtcNow.AddDays(-30),
            ClientActorId: venueless ? Guid.NewGuid() : null, TenantId: rowTenant);

        return Render<BookingDetail>(p => p
            .Add(c => c.Booking, booking)
            .Add(c => c.TenantId, TenantGuid)
            .Add(c => c.ContextLine, "Дарія Коваль")
            .Add(c => c.ClassTitle, "Ранкова Hatha"));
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

    // #6294 Q2 — a venue-less booking has no studio: no cancel path and no studio window exist for it, so
    // the key is ABSENT rather than offered against the caller's tenant. The control is the first test in
    // this class (72h out, a studio booking, key present); this row differs from it only in having no studio.
    [Fact]
    public void VenuelessBooking_HasNoCancelKey_AndAsksNoStudioForAWindow()
    {
        RenderDetail(DateTimeOffset.UtcNow.AddHours(72), venueless: true);

        Assert.False(HasCancelKey());
        Assert.Empty(_client.WindowAskedFor);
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
             .Add(c => c.ContextLine, "Дарія Коваль")
             .Add(c => c.ClassTitle, "Ранкова Hatha")
             .Add(c => c.ShowClientCard, showClientCard);
            if (onOpenClass is not null) p.Add(c => c.OnOpenClass, onOpenClass);
            if (onOpenClient is not null) p.Add(c => c.OnOpenClient, onOpenClient);
        });
    }

    private sealed class FakeBookingAdminClient : IBookingAdminClient
    {
        public List<Guid> WindowAskedFor { get; } = [];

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
