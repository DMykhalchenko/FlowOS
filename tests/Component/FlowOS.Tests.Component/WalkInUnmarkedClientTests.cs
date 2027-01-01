// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Web.Attendance;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using BookingEntity = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using AttSlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #7921 / DEC-362 — the two answers of «Walk-in без відмітки»: «Відмітити» and «Скасувати запис». Each is asserted by what was WRITTEN, and a caller the item does not name is refused.
public sealed class WalkInUnmarkedClientTests
{
    private static readonly DateTimeOffset Now = new(2099, 6, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly TenantId _space = TenantId.New();
    private readonly PlatformActorId _host = PlatformActorId.New();
    private readonly Guid _clientId = Guid.NewGuid();
    private readonly BookingEntity _booking;
    private ActOccurrence _occurrence;
    private readonly List<ActionItem> _items = [];
    private bool _isAdmin = true;
    private bool _mayConduct = true;
    private bool _isHost;

    public WalkInUnmarkedClientTests()
    {
        var slot = Guid.NewGuid();
        _booking = BookingEntity.CreateForWalkIn(_space, new BookingClientId(_clientId), new BookingSlotId(slot), false, false, true, Now.AddMinutes(-20));
        _booking.Confirm(8, false, Now.AddMinutes(-20));
        _occurrence = ActOccurrence.Open(_space, new AttSlotId(slot), TrustSubjectRef.From(PlatformActorId.New()), Now.AddHours(1), "Hatha");
    }

    private void OpenItem() => _items.Add(ActionItem.Create(
        _space, ActionItemRecipient.ForSpace(_space), ActionItemType.WalkInUnmarked, ActionItemSubjectKind.Booking, _booking.Id.Value, Now, Now, Now.AddHours(1), Now));

    private WalkInUnmarkedClient Client()
    {
        var authority = Substitute.For<ISpaceAuthority>();
        authority.IsOwnerOrAdminAsync(Arg.Any<PlatformActorId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(_isAdmin));

        var items = Substitute.For<IActionItemRepository>();
        items.GetOpenBySubjectAsync(Arg.Any<ActionItemType>(), Arg.Any<ActionItemSubjectKind>(), Arg.Any<Guid>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<ActionItem>>([.. _items.Where(i => i.Status == ActionItemStatus.Open && i.SubjectId == call.ArgAt<Guid>(2))]));

        var bookings = Substitute.For<IBookingRepository>();
        bookings.FindAsync(Arg.Any<FlowOS.Modules.Booking.Domain.ValueObjects.BookingId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(call => call.ArgAt<FlowOS.Modules.Booking.Domain.ValueObjects.BookingId>(0) == _booking.Id ? _booking : null);

        var occurrences = Substitute.For<IActOccurrenceRepository>();
        occurrences.FindBySlotAsync(Arg.Any<AttSlotId>(), Arg.Any<TenantId?>(), Arg.Any<CancellationToken>()).Returns(_occurrence);
        occurrences.FindAsync(Arg.Any<ActOccurrenceId>(), Arg.Any<TenantId?>(), Arg.Any<CancellationToken>()).Returns(_occurrence);

        var attendance = Substitute.For<IAttendanceAdminClient>();
        attendance.MayConductAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(_mayConduct));

        var services = new ServiceCollection();
        services.AddSingleton(authority);
        services.AddSingleton(items);
        services.AddSingleton(bookings);
        services.AddSingleton(Substitute.For<IClientRepository>());
        services.AddSingleton(occurrences);
        var hosts = Substitute.For<ITenantHostResolver>();
        hosts.IsHostOfTenantAsync(_space, _host, Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(_isHost));
        services.AddSingleton(hosts);
        services.AddSingleton(new FindOccurrenceBySlotQueryHandler(occurrences));
        services.AddSingleton(new RecordStudentPresentHandler(occurrences));
        services.AddSingleton(new CancelWalkInBookingHandler(bookings, new FixedClock(Now)));
        return new WalkInUnmarkedClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), attendance);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Fact]
    public async Task Mark_WritesAWalkInPresentPart_ForTheBookingsClient()
    {
        OpenItem();

        var result = await Client().MarkAsync(_space.Value, _booking.Id.Value, _host, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var part = Assert.Single(_occurrence.Parts, p => p.Role == ActRole.Student);
        Assert.Equal(CommitKind.WalkIn, part.CommitKind);
        Assert.Equal(PartFulfilment.Present, part.Fulfilment);
        Assert.Equal(BookingStatus.Confirmed, _booking.Status);
    }

    [Fact]
    public async Task Cancel_CancelsTheBooking_HoursAfterTheConfirmation_AndMarksNobody()
    {
        OpenItem();

        var result = await Client().CancelAsync(_space.Value, _booking.Id.Value, _host, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(BookingStatus.Cancelled, _booking.Status);
        Assert.DoesNotContain(_occurrence.Parts, p => p.Role == ActRole.Student);
    }

    [Fact]
    public async Task ACallerWhoDoesNotAdministerTheSpace_IsRefused_AndNothingIsWritten()
    {
        OpenItem();
        _isAdmin = false;
        var client = Client();

        Assert.Equal(WalkInUnmarkedClient.NotAllowed, (await client.MarkAsync(_space.Value, _booking.Id.Value, _host, CancellationToken.None)).ErrorCode);
        Assert.Equal(WalkInUnmarkedClient.NotAllowed, (await client.CancelAsync(_space.Value, _booking.Id.Value, _host, CancellationToken.None)).ErrorCode);
        Assert.Equal(BookingStatus.Confirmed, _booking.Status);
        Assert.DoesNotContain(_occurrence.Parts, p => p.Role == ActRole.Student);
    }

    [Fact]
    public async Task ABookingWithNoOpenItem_IsRefused_ForBothAnswers()
    {
        var client = Client();

        Assert.False((await client.MarkAsync(_space.Value, _booking.Id.Value, _host, CancellationToken.None)).IsSuccess);
        Assert.False((await client.CancelAsync(_space.Value, _booking.Id.Value, _host, CancellationToken.None)).IsSuccess);
        Assert.Equal(BookingStatus.Confirmed, _booking.Status);
    }

    // #14053 (DEC-458) — the class is a teacher's; the mark of a studio Host reaches the aggregate as a Host's.
    [Fact]
    public async Task Mark_ByAStudioHost_OnATeachersClass_IsWritten()
    {
        OpenItem();
        _isHost = true;
        _occurrence = ActOccurrence.OpenOnSchedule(
            _space, new AttSlotId(_booking.SlotId.Value), TrustSubjectRef.From(_host), Now.AddHours(1), conductor: TrustSubjectRef.From(PlatformActorId.New()));

        var result = await Client().MarkAsync(_space.Value, _booking.Id.Value, _host, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(_occurrence.Parts, p => p.Role == ActRole.Student);
    }

    [Fact]
    public async Task Mark_ByWhoeverTheClassGateRefuses_IsRefused()
    {
        OpenItem();
        _mayConduct = false;

        var result = await Client().MarkAsync(_space.Value, _booking.Id.Value, _host, CancellationToken.None);

        Assert.Equal("act.not_conductor", result.ErrorCode);
        Assert.DoesNotContain(_occurrence.Parts, p => p.Role == ActRole.Student);
    }
}
