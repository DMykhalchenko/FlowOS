// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Web.Billing;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Memberships;
using FlowOS.Web.Notifications;
using FlowOS.Web.Notifications.ActionItems;
using FlowOS.Web.Payments;
using FlowOS.Web.Profile;
using FlowOS.Web.Shell;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #13856 — what the first-party API answers for «Потребує дії»: the rows «Актуальне» of the web gathers, in its order and its words, each with where a press leads.
public sealed class MyActionsClientTests : FlowOSTestContext
{
    // 12:00 in Kyiv.
    private static readonly DateTimeOffset Now = new(2027, 1, 12, 10, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Actor = new(Guid.NewGuid());

    private sealed class StoppedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly IActionItemsClient _actions = Substitute.For<IActionItemsClient>();
    private readonly IStudentBookingClient _bookings = Substitute.For<IStudentBookingClient>();
    private readonly IBookingPaymentMarkClient _payments = Substitute.For<IBookingPaymentMarkClient>();
    private readonly IStudentMembershipsClient _memberships = Substitute.For<IStudentMembershipsClient>();
    private readonly IProCardMissingRowClient _card = Substitute.For<IProCardMissingRowClient>();
    private readonly IOnlinePaymentLimitReminderClient _limits = Substitute.For<IOnlinePaymentLimitReminderClient>();
    private readonly IProfileReminderClient _profiles = Substitute.For<IProfileReminderClient>();
    private readonly IPersonPrincipalReader _principals = Substitute.For<IPersonPrincipalReader>();
    private readonly ITrustReflectionSource _reflections = Substitute.For<ITrustReflectionSource>();
    private readonly ClaimsPrincipal _person = new(new ClaimsIdentity("test"));

    public MyActionsClientTests()
    {
        var clock = new StoppedClock();
        Services.AddSingleton<TimeProvider>(clock);
        Services.AddSingleton(new FlowOS.Web.Scheduling.StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), clock));
        _actions.GetOpenAsync(Actor.Value, Arg.Any<CancellationToken>()).Returns([]);
        _bookings.GetUpcomingBookingsAsync(Actor, Arg.Any<CancellationToken>()).Returns([]);
        _payments.ReadManyAsync(default!, default).ReturnsForAnyArgs(new BookingPaymentRead(new Dictionary<Guid, BookingPaymentMark>(), new Dictionary<Guid, BookingPaymentDue>()));
        _memberships.GetMineAsync(Actor, Arg.Any<CancellationToken>()).Returns([]);
        _principals.ReadAsync(Actor).Returns(_person);
        _card.GetAsync(_person, Arg.Any<CancellationToken>()).Returns((ProCardMissingRow?)null);
        _limits.GetAsync(_person, Actor, Arg.Any<CancellationToken>()).Returns([]);
        _profiles.GetAsync(_person, Actor, Arg.Any<CancellationToken>()).Returns([]);
    }

    private MyActionsClient Build(params ReleaseFlag[] on) => new(_actions, _bookings, _payments, _reflections, _memberships, _card, _limits, _profiles, _principals,
        Services.GetRequiredService<INeedsActionRows>(), new OnlyReleaseFlagGate(on), new StoppedClock(), NullLogger<MyActionsClient>.Instance);

    private Task<IReadOnlyList<MyAction>> Read() => Build().GetAsync(Actor, CancellationToken.None);

    private void Stored(params ActionItemRow[] rows) => _actions.GetOpenAsync(Actor.Value, Arg.Any<CancellationToken>()).Returns(rows);

    private static ActionItemRow Row(ActionItemType type, ActionItemSubjectKind subject, Guid? slot = null, bool forSpace = false, Guid? tenant = null, DateTimeOffset? deadline = null) =>
        new(new ActionItemDto(Guid.NewGuid(), type, subject, Guid.NewGuid(), deadline, Now, Now.AddHours(9), ActionItemStatus.Open, null, forSpace, tenant), "Yoga", slot);

    private EnrichedBookingDto Owes(string title, long kopecks, DateTimeOffset payBy, string status = "Confirmed")
    {
        var booking = new EnrichedBookingDto(Guid.NewGuid(), Guid.NewGuid(), "Studio", Guid.NewGuid(), title, Now.AddHours(26), Now.AddHours(27), status, null, null, null);
        _bookings.GetUpcomingBookingsAsync(Actor, Arg.Any<CancellationToken>()).Returns([booking]);
        _payments.ReadManyAsync(default!, default).ReturnsForAnyArgs(new BookingPaymentRead(
            new Dictionary<Guid, BookingPaymentMark> { [booking.BookingId] = BookingPaymentMark.AwaitingPayment },
            new Dictionary<Guid, BookingPaymentDue> { [booking.BookingId] = new(kopecks, payBy) }));
        return booking;
    }

    [Fact]
    public async Task AnOwnUnpaidBooking_SaysItsSum_AndOpensTheClass()
    {
        var booking = Owes("Mat Pilates", 35000, Now.AddHours(20));

        var row = Assert.Single(await Read());

        Assert.Equal(("₴", "Mat Pilates", "350 ₴"), (row.Glyph, row.Name, row.Pill));
        Assert.Equal((booking.SlotId, (string?)null), (row.ClassId!.Value, row.Href));
    }

    [Fact]
    public async Task ABookingThatIsOnlyAsked_OwesNothing()
    {
        Owes("Mat Pilates", 35000, Now.AddHours(20), status: "Requested");

        Assert.Empty(await Read());
    }

    [Fact]
    public async Task TheOwnPayment_StandsAmongTheStoredRows_ByItsDeadline()
    {
        Owes("Mat Pilates", 35000, Now.AddHours(20));
        Stored(
            Row(ActionItemType.TakeSeat, ActionItemSubjectKind.Slot, Guid.NewGuid(), deadline: Now.AddHours(2)),
            Row(ActionItemType.ClassInvitation, ActionItemSubjectKind.Booking, deadline: Now.AddHours(40)));

        Assert.Equal(["TakeSeat", "PaymentAwaiting", "ClassInvitation"], (await Read()).Select(r => r.ActionType));
    }

    [Theory]
    [InlineData(ActionItemType.TakeSeat)]
    [InlineData(ActionItemType.SeekMatch)]
    [InlineData(ActionItemType.LeaderChanged)]
    public async Task AClassThePersonComesTo_OpensAsAClass(ActionItemType type)
    {
        var slot = Guid.NewGuid();
        Stored(Row(type, ActionItemSubjectKind.Slot, slot));

        var row = Assert.Single(await Read());

        Assert.Equal((slot, (string?)null), (row.ClassId!.Value, row.Href));
    }

    [Theory]
    [InlineData(ActionItemType.MarkAttendance, false)]
    [InlineData(ActionItemType.LowAttendance, false)]
    [InlineData(ActionItemType.JoinOnline, false)]
    [InlineData(ActionItemType.TakeSeat, true)]
    public async Task AClassThePersonLeads_OrJoinsOnline_OpensItsPageOfTheWeb(ActionItemType type, bool forSpace)
    {
        var slot = Guid.NewGuid();
        Stored(Row(type, ActionItemSubjectKind.Slot, slot, forSpace, tenant: Guid.NewGuid()));

        var row = Assert.Single(await Read());

        Assert.Equal(((Guid?)null, $"/me/event/{slot}"), (row.ClassId, row.Href));
    }

    [Fact]
    public async Task ARowWithASheet_OpensThePageThatHasIt_AndOneWithNothingToOpenIsNotAControl()
    {
        Stored(
            Row(ActionItemType.ClassInvitation, ActionItemSubjectKind.Booking),
            Row(ActionItemType.PaymentAwaiting, ActionItemSubjectKind.Booking));

        var rows = await Read();

        Assert.Equal(("/me/feed", true), (rows[0].Href, rows[0].Opens));
        Assert.Equal(((string?)null, (Guid?)null, false), (rows[1].Href, rows[1].ClassId, rows[1].Opens));
    }

    [Fact]
    public async Task TheRowsThatAreNotStored_FollowTheStored_InTheOrderOfTheWeb()
    {
        Stored(Row(ActionItemType.ClassInvitation, ActionItemSubjectKind.Booking));
        var membership = Guid.NewGuid();
        _memberships.GetMineAsync(Actor, Arg.Any<CancellationToken>()).Returns(
        [
            new StudentMembershipView(membership, Guid.NewGuid(), "Studio", "Plan", 1, 8, false, "Active", Now.AddDays(-20), Now.AddDays(5),
                IsCurrent: true, IsExpiring: true, HasLapsed: false, NotStarted: false, IsPaused: false, IsFinished: false),
        ]);
        _card.GetAsync(_person, Arg.Any<CancellationToken>()).Returns(new ProCardMissingRow(Now.AddDays(3), "/settings/tariff"));
        _profiles.GetAsync(_person, Actor, Arg.Any<CancellationToken>()).Returns([new ProfileReminder(ProfileReminderRole.Student, 3, 5, Actor.Value)]);

        var rows = await Read();

        Assert.Equal([MyActionKind.Item, MyActionKind.Membership, MyActionKind.ProCard, MyActionKind.Profile], rows.Select(r => r.Kind));
        Assert.Equal($"/me/memberships?membership={membership}", rows[1].Href);
        Assert.Equal("/settings/tariff", rows[2].Href);
        Assert.StartsWith("3", rows[3].Note, StringComparison.Ordinal);
    }

    // D20-T1: the door to «Як пройшло?» is the first row, and only while its flag is on, as on the web.
    [Fact]
    public async Task AClassToAnswerAbout_IsTheFirstRow_AndOnlyWithItsFlag()
    {
        var occurrence = Guid.NewGuid();
        _reflections.GetAsync(Actor, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>())
            .Returns([new TrustReflectionFeedItem(occurrence, Guid.NewGuid(), "Yoga", "Studio", Now.AddHours(-1), ClassStartsAt: Now.AddHours(-3))]);
        Stored(Row(ActionItemType.ClassInvitation, ActionItemSubjectKind.Booking));

        var rows = await Build(ReleaseFlags.FeedReflectionRow).GetAsync(Actor, CancellationToken.None);

        Assert.Equal([MyActionKind.Reflection, MyActionKind.Item], rows.Select(r => r.Kind));
        Assert.Equal(("09:00", $"/me/close/{occurrence}", (Guid?)occurrence), (rows[0].When, rows[0].Href, rows[0].ReflectOn));
        Assert.Equal([MyActionKind.Item], (await Read()).Select(r => r.Kind));
    }

    [Fact]
    public async Task WhatIsReadBesideTheStoredRows_AndFails_IsLeftOut()
    {
        Stored(Row(ActionItemType.ClassInvitation, ActionItemSubjectKind.Booking));
        _bookings.GetUpcomingBookingsAsync(Actor, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("read failed"));
        _memberships.GetMineAsync(Actor, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("read failed"));
        _principals.ReadAsync(Actor).ThrowsAsync(new InvalidOperationException("read failed"));

        Assert.Single(await Read());
    }

    // An empty answer would say «nothing waits», which nobody knows.
    [Fact]
    public async Task StoredRowsThatCannotBeRead_AreNotAnEmptyList()
    {
        _actions.GetOpenAsync(Actor.Value, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("read failed"));

        await Assert.ThrowsAsync<InvalidOperationException>(Read);
    }
}
