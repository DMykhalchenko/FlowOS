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

    private IRenderedComponent<BookingDetail> RenderDetail(DateTimeOffset? classStartUtc, string status = nameof(BookingStatus.Confirmed))
    {
        Services.AddScoped<IBookingAdminClient>(_ => new FakeBookingAdminClient());

        var booking = new TenantBookingView(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Дарія Коваль", "Ранкова Hatha",
            classStartUtc, status, DateTimeOffset.UtcNow.AddDays(-30));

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

    private sealed class FakeBookingAdminClient : IBookingAdminClient
    {
        // #5621 — the studio's own setting, asked asynchronously now (BookingDetail.OnParametersSetAsync
        // loads it once per render). Kept at 24h so this suite's existing boundary cases are unchanged.
        public Task<TimeSpan> GetCancellationWindowAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult(TimeSpan.FromHours(24));

        public Task<IReadOnlyList<TenantBookingView>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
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
