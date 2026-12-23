// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Notifications.ActionItems;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #10483 / DEC-267, layer 1 — the one reminder before the reply-by deadline of an ask addressed to a person: in-app and e-mail, once per item, dark behind a flag.
public sealed class ReplyDeadlineReminderSweeperTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 11, 9, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = TenantId.New();

    private readonly List<NotificationRequest> _requested = [];
    private string? _storeFailsFor;

    [Fact]
    public async Task ADeadlineInsideTheLead_RemindsThePerson_OnceOnEachChannel_HoweverOftenTheSweepRuns()
    {
        var person = Guid.NewGuid();
        var item = Item(ActionItemType.SubstitutionRequest, RecipientRef.ForActor(person), Now.AddMinutes(90));
        var sweeper = Sweeper(flagOn: true, item);

        var first = await sweeper.SweepAsync(CancellationToken.None);
        _requested.ForEach(r => r.MarkSent("attempt-1", "msg-1", Now));
        var second = await sweeper.SweepAsync(CancellationToken.None);

        Assert.Equal(2, first);
        Assert.Equal(0, second);
        Assert.Equal(
            [NotificationChannel.Email, NotificationChannel.InApp], _requested.Select(r => r.Channel).Order());
        Assert.All(_requested, r => Assert.Equal(ReplyDeadlineReminder.TemplateKey, r.TemplateKey));
        Assert.All(_requested, r => Assert.Equal($"actor:{person}", r.RecipientRef));
        Assert.All(_requested, r => Assert.Equal(item.Id.ToString(), r.CorrelationKey));
        // 10:30 UTC on 11 January is 12:30 in Kyiv.
        Assert.All(_requested, r => Assert.Equal("12:30", r.Parameters["Until"]));
        Assert.All(_requested, r => Assert.Equal("/me/feed", r.Parameters[NotificationParameterKeys.TargetRoute]));
    }

    [Fact]
    public async Task ADeadlineInsideThePersonsQuietHours_IsRemindedALeadBeforeTheWindowStarts_NotALeadBeforeTheDeadline()
    {
        // 11:00–13:00 UTC is the person's window and the deadline is 12:30 inside it. Now is 09:00: two hours before the window, though 3.5 hours before the deadline.
        var person = PlatformActorId.New();
        var window = PlatformQuietHours.Create(person, true, new TimeOnly(11, 0), new TimeOnly(13, 0), "UTC");
        var item = Item(ActionItemType.ClassInvitation, RecipientRef.ForActor(person.Value), Now.AddHours(3).AddMinutes(30));

        var withWindow = await Sweeper(flagOn: true, window, item).SweepAsync(CancellationToken.None);
        var requestedWithWindow = _requested.Count;
        _requested.Clear();
        var withoutWindow = await Sweeper(flagOn: true, window: null, item).SweepAsync(CancellationToken.None);

        Assert.Equal(2, withWindow);
        Assert.Equal(2, requestedWithWindow);
        Assert.Equal(0, withoutWindow);
    }

    [Fact]
    public async Task ADeadlineInsideAWindowThatAlreadyHoldsPastIt_IsNotRemindedAfterAll()
    {
        // Now (09:00) is inside the person's 08:00–13:00 window, and so is the deadline at 11:00: a request made now would wait until 13:00.
        var person = PlatformActorId.New();
        var window = PlatformQuietHours.Create(person, true, new TimeOnly(8, 0), new TimeOnly(13, 0), "UTC");
        var item = Item(ActionItemType.ClassInvitation, RecipientRef.ForActor(person.Value), Now.AddHours(2));

        Assert.Equal(0, await Sweeper(flagOn: true, window, item).SweepAsync(CancellationToken.None));
    }

    [Fact]
    public async Task AnAskThatFailsToBeReminded_DoesNotStopTheAsksAfterIt()
    {
        var unlucky = Guid.NewGuid();
        var lucky = Guid.NewGuid();
        var first = Item(ActionItemType.ClassInvitation, RecipientRef.ForActor(unlucky), Now.AddMinutes(20));
        var second = Item(ActionItemType.ClassInvitation, RecipientRef.ForActor(lucky), Now.AddMinutes(40));
        _storeFailsFor = $"actor:{unlucky}";

        var requested = await Sweeper(flagOn: true, first, second).SweepAsync(CancellationToken.None);

        Assert.Equal(2, requested);
        Assert.All(_requested, r => Assert.Equal($"actor:{lucky}", r.RecipientRef));
    }

    [Fact]
    public async Task ADeadlineBeyondTheLead_IsNotRemindedYet()
    {
        var item = Item(ActionItemType.ClassInvitation, RecipientRef.ForActor(Guid.NewGuid()), Now.AddHours(3));

        Assert.Equal(0, await Sweeper(flagOn: true, item).SweepAsync(CancellationToken.None));
    }

    [Fact]
    public async Task ADeadlineThatHasPassed_IsNotReminded()
    {
        var item = Item(ActionItemType.ClassInvitation, RecipientRef.ForActor(Guid.NewGuid()), Now.AddMinutes(-5));

        Assert.Equal(0, await Sweeper(flagOn: true, item).SweepAsync(CancellationToken.None));
    }

    [Fact]
    public async Task AnAskToASpace_IsNotReminded_BecauseNoPersonIsAddressed()
    {
        var item = Item(ActionItemType.SlotHostingRequest, ActionItemRecipient.ForSpace(Tenant), Now.AddMinutes(30));

        Assert.Equal(0, await Sweeper(flagOn: true, item).SweepAsync(CancellationToken.None));
    }

    [Fact]
    public async Task WithTheFlagOff_NothingIsRequested()
    {
        var item = Item(ActionItemType.SubstitutionRequest, RecipientRef.ForActor(Guid.NewGuid()), Now.AddMinutes(30));
        var sweeper = Sweeper(flagOn: true, item);
        var dark = Sweeper(flagOn: false, item);

        Assert.Equal(0, await dark.SweepAsync(CancellationToken.None));
        Assert.Empty(_requested);
        Assert.Equal(2, await sweeper.SweepAsync(CancellationToken.None));
    }

    [Fact]
    public void TheReminder_IsAnAdjustableOneShotType_AndOnlyAsksThatWaitForAReplyAreRemindedOf()
    {
        Assert.True(OneShotReminderTemplates.Contains(ReplyDeadlineReminder.TemplateKey));
        Assert.Equal(TimeSpan.FromHours(2), ReplyDeadlineReminder.Lead);
        Assert.Equal(
            [ActionItemType.SubstitutionRequest, ActionItemType.SlotHostingRequest, ActionItemType.ClassInvitation, ActionItemType.BookingTransferProposal],
            ReplyDeadlineReminder.Types);
    }

    private static ActionItem Item(ActionItemType type, RecipientRef recipient, DateTimeOffset deadline) =>
        Item(type, ActionItemRecipient.From(recipient), deadline);

    private static ActionItem Item(ActionItemType type, ActionItemRecipient recipient, DateTimeOffset deadline) =>
        ActionItem.Create(
            Tenant, recipient, type, ActionItemSubjectKind.SubstitutionRequest, Guid.NewGuid(),
            Now.AddDays(-1), Now.AddDays(-1), deadline);

    private ReplyDeadlineReminderSweeper Sweeper(bool flagOn, params ActionItem[] items) => Sweeper(flagOn, window: null, items);

    private ReplyDeadlineReminderSweeper Sweeper(bool flagOn, PlatformQuietHours? window, params ActionItem[] items)
    {
        var repository = Substitute.For<IActionItemRepository>();
        repository.GetOpenWithDeadlineBetweenAsync(
                Arg.Any<IReadOnlyCollection<ActionItemType>>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var types = call.ArgAt<IReadOnlyCollection<ActionItemType>>(0);
                var from = call.ArgAt<DateTimeOffset>(1);
                var to = call.ArgAt<DateTimeOffset>(2);
                return Task.FromResult<IReadOnlyList<ActionItem>>(
                    items.Where(i => types.Contains(i.Type) && i.DeadlineUtc > from && i.DeadlineUtc <= to).ToList());
            });

        var flags = Substitute.For<IReleaseFlagGate>();
        flags.IsEnabled(ReleaseFlags.NotificationsReplyDeadlineReminder).Returns(flagOn);

        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(),
            Arg.Any<string>(), Arg.Any<CancellationToken>())
            // Mirrors NotificationRepository.ExistsForCorrelationAsync: any row of a one-shot template, otherwise only one still Requested.
            .Returns(call => _requested.Any(r =>
                r.RecipientRef == call.ArgAt<string>(1)
                && r.CorrelationKey == call.ArgAt<string>(2)
                && r.Channel == call.ArgAt<NotificationChannel>(3)
                && (r.Channel == NotificationChannel.InApp || OneShotReminderTemplates.Contains(call.ArgAt<string>(4))
                    || r.Status == NotificationDeliveryStatus.Requested)));
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                if (call.ArgAt<NotificationRequest>(0).RecipientRef == _storeFailsFor)
                    throw new TimeoutException("the store is gone");

                _requested.Add(call.ArgAt<NotificationRequest>(0));
                return Task.FromResult(true);
            });
        var quietHours = Substitute.For<IQuietHoursRepository>();
        quietHours.FindAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(window));
        var defaults = Substitute.For<ITenantNotificationDefaultsRepository>();
        var request = new RequestNotificationHandler(
            notifications,
            ExplicitEmailOptIn.Preferences(),
            ExplicitEmailOptIn.PlatformPreferences(),
            quietHours,
            Substitute.For<IDigestPreferenceRepository>(),
            defaults,
            new Clock());

        return new ReplyDeadlineReminderSweeper(
            repository, new QuietHoursWindowResolver(quietHours, defaults), request, flags, new Clock(), NullLogger<ReplyDeadlineReminderSweeper>.Instance);
    }

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
