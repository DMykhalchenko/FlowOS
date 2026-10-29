// SPDX-License-Identifier: Apache-2.0
using System.Collections.Immutable;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Application;

// #8685 - the two sweeps of layer 3: the scrub of rows ABOUT an erased client, and the 12-month retention.
public sealed class NotificationRetentionAndSubjectScrubTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly Guid Client = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 10, 29, 12, 0, 0, TimeSpan.Zero);

    private readonly INotificationErasureStore _store = Substitute.For<INotificationErasureStore>();

    private static NotificationRequest About(Guid client) =>
        NotificationRequest.Create(
            Tenant, NotificationChannel.Email, "booking.host_notified", $"actor:{Guid.NewGuid()}", "b", true, false,
            parameters: ImmutableDictionary<string, string>.Empty
                .Add("Name", "Олена").Add(NotificationParameterKeys.SubjectClientId, client.ToString()));

    [Fact]
    public async Task Scrub_NothingAboutTheClient_SavesNothing()
    {
        _store.GetBySubjectClientAsync(Tenant, Client, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<NotificationRequest>)[]);

        await new ScrubClientSubjectNotificationsHandler(_store)
            .HandleAsync(new ScrubClientSubjectNotificationsCommand(Tenant, Client), CancellationToken.None);

        await _store.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task Scrub_RowsAboutTheClient_AreScrubbedInBatchesUntilNoneIsLeft()
    {
        var first = new[] { About(Client), About(Client) };
        var second = new[] { About(Client) };
        _store.GetBySubjectClientAsync(Tenant, Client, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<NotificationRequest>)first, (IReadOnlyList<NotificationRequest>)second, (IReadOnlyList<NotificationRequest>)[]);

        await new ScrubClientSubjectNotificationsHandler(_store)
            .HandleAsync(new ScrubClientSubjectNotificationsCommand(Tenant, Client), CancellationToken.None);

        Assert.All(first.Concat(second), n => Assert.Equal("—", n.Parameters["Name"]));
        await _store.Received(2).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // A batch in which nothing can change must end the loop instead of reading the same rows for ever.
    [Fact]
    public async Task Scrub_ABatchNothingInWhichChanges_StopsInsteadOfLooping()
    {
        var other = About(Guid.NewGuid());
        _store.GetBySubjectClientAsync(Tenant, Client, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<NotificationRequest>)[other]);

        await new ScrubClientSubjectNotificationsHandler(_store)
            .HandleAsync(new ScrubClientSubjectNotificationsCommand(Tenant, Client), CancellationToken.None);

        await _store.Received(1).GetBySubjectClientAsync(Tenant, Client, Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Purge_CutsOffTwelveMonthsBack_AndRunsBatchesUntilOneIsShort()
    {
        var cutoff = Now.AddMonths(-12);
        _store.DeleteRequestedBeforeAsync(cutoff, 500, Arg.Any<CancellationToken>()).Returns(500, 500, 123);

        var deleted = await new PurgeExpiredNotificationsHandler(_store)
            .HandleAsync(new PurgeExpiredNotificationsCommand(Now), CancellationToken.None);

        Assert.Equal(1123, deleted);
        await _store.Received(3).DeleteRequestedBeforeAsync(cutoff, 500, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Purge_NothingExpired_DeletesNothing()
    {
        _store.DeleteRequestedBeforeAsync(Arg.Any<DateTimeOffset>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(0);

        var deleted = await new PurgeExpiredNotificationsHandler(_store)
            .HandleAsync(new PurgeExpiredNotificationsCommand(Now), CancellationToken.None);

        Assert.Equal(0, deleted);
        Assert.Equal(12, PurgeExpiredNotificationsHandler.RetentionMonths);
    }
}
