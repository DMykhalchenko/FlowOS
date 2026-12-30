// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Web.Notifications;
using FlowOS.Web.Notifications.ActionItems;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #13850 — what the first-party API answers for «Події»: the words of the page of the web, and what a press opens.
public sealed class MyEventsClientTests : FlowOSTestContext
{
    private static readonly DateTimeOffset At = new(2027, 1, 12, 10, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Actor = new(Guid.NewGuid());

    private readonly IPersonalNotificationsClient _notifications = Substitute.For<IPersonalNotificationsClient>();
    private readonly IActionItemsClient _actions = Substitute.For<IActionItemsClient>();

    public MyEventsClientTests()
    {
        _actions.GetOpenAsync(Actor.Value, Arg.Any<CancellationToken>()).Returns([]);
        _actions.GetClosedAsync(Actor.Value, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([]);
    }

    private MyEventsClient Build() => new(_notifications, _actions, Services.GetRequiredService<IMyEventRows>(), NullLogger<MyEventsClient>.Instance);

    private void Answer(params NotificationDto[] rows) =>
        _notifications.GetMyNotificationsAsync(Actor.Value, Arg.Any<CancellationToken>()).Returns(NotificationsAdminResult<IReadOnlyList<NotificationDto>>.Success(rows));

    private static NotificationDto Row(string key, int minutesAgo = 0, string? target = null, Dictionary<string, string>? facts = null) =>
        new(Guid.NewGuid(), "Email", key, $"actor:{Actor.Value}", $"x:{minutesAgo}", "Sent", At.AddMinutes(-minutesAgo), TargetRoute: target, LabelParameters: facts);

    [Fact]
    public async Task ANotification_CarriesItsWords_AndTheDetailWithTheClassItIsAbout()
    {
        var slot = Guid.NewGuid();
        Answer(Row("booking.host_notified", target: $"/me/event/{slot}", facts: new() { ["Name"] = "Olena", ["ClassName"] = "Yoga" }));

        var row = Assert.Single(await Build().GetAsync(Actor, CancellationToken.None));

        Assert.Equal(("Olena", "signed up", true), (row.Strong, row.Text, row.Dot));
        Assert.True(row.Opens);
        Assert.Equal(($"/me/event/{slot}", row.Id), (row.Detail!.TargetHref, row.Detail.HideNotificationId));
        Assert.Contains(row.Detail.Facts, f => f.Value == "Yoga");
    }

    [Fact]
    public async Task TheList_IsNewestFirst()
    {
        var (older, newer) = (Row("booking.confirmed", 60), Row("booking.confirmed", 5));
        Answer(older, newer);

        Assert.Equal([newer.Id, older.Id], (await Build().GetAsync(Actor, CancellationToken.None)).Select(r => r.Id));
    }

    [Fact]
    public async Task ActionsThatCannotBeRead_LeaveTheHistory()
    {
        Answer(Row("booking.confirmed"));
        _actions.GetOpenAsync(Actor.Value, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("read failed"));

        Assert.Single(await Build().GetAsync(Actor, CancellationToken.None));
    }

    [Fact]
    public async Task ReadingAndHiding_NameThePersonAndTheEvent()
    {
        var id = Guid.NewGuid();
        _notifications.MarkOneReadAsync(Actor.Value, id, Arg.Any<CancellationToken>()).Returns(NotificationsAdminResult<bool>.Success(true));
        _notifications.HideOneAsync(Actor.Value, id, Arg.Any<CancellationToken>()).Returns(NotificationsAdminResult<bool>.Success(false));

        await Build().ReadAsync(Actor, id, CancellationToken.None);
        await Build().HideAsync(Actor, id, CancellationToken.None);

        await _notifications.Received(1).MarkOneReadAsync(Actor.Value, id, Arg.Any<CancellationToken>());
        await _notifications.Received(1).HideOneAsync(Actor.Value, id, Arg.Any<CancellationToken>());
    }
}
