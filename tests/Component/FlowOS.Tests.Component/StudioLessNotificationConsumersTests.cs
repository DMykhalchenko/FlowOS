// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.LiveSignals;
using FlowOS.BuildingBlocks.Application.Privacy;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Web.Feed;
using FlowOS.Web.LiveSignals;
using FlowOS.Web.Notifications;
using FlowOS.Web.Privacy;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-366 / the studio-less notifications chain, slice (c) — the four events of a NotificationRequest carry a nullable tenant, and the consumers
// of those events and of the by-recipient readers must work when it is null: one that needs a tenant skips, one that addresses a person works
// without it, none throws (an outbox subscriber that throws turns the event into a poison row for every other subscriber of it).
public sealed class StudioLessNotificationConsumersTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 18, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Actor = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ClientId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly TenantId Studio = new(Guid.Parse("33333333-3333-3333-3333-333333333333"));

    private static OutboxMessage MessageOf(object @event, TenantId? tenant) =>
        OutboxMessage.For(tenant, @event.GetType().FullName!, JsonSerializer.Serialize(@event, @event.GetType()), Now);

    private static IEnumerable<object> TheFourEvents(TenantId? tenant)
    {
        var id = NotificationId.New();
        yield return new NotificationRequested(tenant, id, NotificationChannel.Email, "attendance.class.closed", $"actor:{Actor}", Now, "occ-1");
        yield return new NotificationSent(tenant, id, NotificationChannel.Email, Now, "provider-1", "attempt-1");
        yield return new NotificationFailed(tenant, id, NotificationChannel.Email, "smtp_refused", Now, "attempt-1", 1, true);
        yield return new NotificationUndeliverable(tenant, id, NotificationChannel.Email, "no_address", Now, "attempt-1");
    }

    // The tracker is the consumer that used to throw on a null tenant. A recording subclass shows whether it ACTED.
    private sealed class RecordingTracker(INotificationRepository notifications, ILogger? logger = null)
        : DataExportDeliveryTracker(notifications, logger ?? NullLogger.Instance)
    {
        public int Acted { get; private set; }

        public override string EventType => typeof(NotificationSent).FullName!;

        protected override Task ActAsync(DataExportPackageId packageId, NotificationDeliveryPayload payload, CancellationToken cancellationToken)
        {
            Acted++;
            return Task.CompletedTask;
        }
    }

    private static NotificationRequest AnExportReadyMail(Guid packageId) =>
        NotificationRequest.Create(
            TenantId.Platform, NotificationChannel.Email, PrivacyNotificationTemplateKeys.ExportReady, $"actor:{Actor}", packageId.ToString(),
            channelConfigured: true, duplicateRequest: false);

    private sealed class CapturingLogger : ILogger
    {
        public List<LogLevel> Levels { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Levels.Add(logLevel);
    }

    // Slice (d) — the tracker tells the two shapes of «no tenant in the payload» apart by asking for the row without a tenant. A request that
    // really has no studio is found: not an export, nothing to say. The control is the payload that lost its tenant: the row is not found without
    // one, so the tracker warns — and neither case throws, because a throw is a poison row for every other subscriber of the event.
    [Fact]
    public async Task TheDeliveryTracker_DoesNotThrow_OnAnyOfTheFourEventsWithoutATenant_ActsOnNone_AndIsSilentWhenTheRequestReallyHasNoStudio()
    {
        var studioLess = NotificationRequest.Create(
            null, NotificationChannel.Email, "attendance.class.closed", $"actor:{Actor}", "occ-1", channelConfigured: true, duplicateRequest: false);
        var notifications = Substitute.For<INotificationRepository>();
        notifications.FindAsync(Arg.Any<NotificationId>(), null, Arg.Any<CancellationToken>()).Returns(studioLess);
        var logger = new CapturingLogger();
        var tracker = new RecordingTracker(notifications, logger);

        foreach (var @event in TheFourEvents(tenant: null))
            await tracker.HandleAsync(MessageOf(@event, tenant: null), CancellationToken.None);

        Assert.Equal(0, tracker.Acted);
        Assert.DoesNotContain(LogLevel.Warning, logger.Levels);
    }

    [Fact]
    public async Task TheDeliveryTracker_WarnsAndDoesNotThrow_WhenThePayloadLostATenantTheRowHas()
    {
        var notifications = Substitute.For<INotificationRepository>();
        notifications.FindAsync(Arg.Any<NotificationId>(), null, Arg.Any<CancellationToken>()).Returns((NotificationRequest?)null);
        var logger = new CapturingLogger();
        var tracker = new RecordingTracker(notifications, logger);

        foreach (var @event in TheFourEvents(tenant: null))
            await tracker.HandleAsync(MessageOf(@event, tenant: null), CancellationToken.None);

        Assert.Equal(0, tracker.Acted);
        Assert.Equal(4, logger.Levels.Count(l => l == LogLevel.Warning));
    }

    // The control: an export-ready mail under the platform tenant reaches the same code and IS acted on, so the zero above is the null tenant and
    // not a tracker that never acts. And a payload with no notification id is still unreadable — the loud failure the null tenant must not weaken.
    [Fact]
    public async Task TheDeliveryTracker_StillActsOnTheExportMailUnderThePlatformTenant_AndStillRefusesAnUnreadablePayload()
    {
        var packageId = Guid.NewGuid();
        var mail = AnExportReadyMail(packageId);
        var notifications = Substitute.For<INotificationRepository>();
        notifications.FindAsync(mail.Id, TenantId.Platform, Arg.Any<CancellationToken>()).Returns(mail);
        var tracker = new RecordingTracker(notifications);

        await tracker.HandleAsync(
            MessageOf(new NotificationSent(TenantId.Platform, mail.Id, NotificationChannel.Email, Now, "provider-1", "attempt-1"), TenantId.Platform),
            CancellationToken.None);

        Assert.Equal(1, tracker.Acted);

        var unreadable = OutboxMessage.For(null, typeof(NotificationSent).FullName!, "{}", Now);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => tracker.HandleAsync(unreadable, CancellationToken.None));
        Assert.Equal("outbox.notification_delivery_unreadable", ex.Message);
    }

    // «An outbox row without a tenant deserialises into each of them and into every consumer's own payload record.»
    [Fact]
    public void AnEventWithoutATenant_DeserialisesIntoTheConsumersPayload_WithANullTenantAndItsId()
    {
        foreach (var @event in TheFourEvents(tenant: null))
        {
            var payload = JsonSerializer.Deserialize<DataExportDeliveryTracker.NotificationDeliveryPayload>(JsonSerializer.Serialize(@event, @event.GetType()));

            Assert.NotNull(payload);
            Assert.Null(payload.TenantId);
            Assert.NotNull(payload.NotificationId);
        }
    }

    private readonly LiveSignalBroker _broker = new(NullLogger<LiveSignalBroker>.Instance);
    private readonly IPersonalDataSubjectResolver _subjects = Substitute.For<IPersonalDataSubjectResolver>();
    private readonly List<LiveSignal> _heard = [];

    private InboxChangedOnNotificationRequestedHandler InboxHandler() =>
        new(_broker, _subjects, NullLogger<InboxChangedOnNotificationRequestedHandler>.Instance);

    [Fact]
    public async Task TheInboxSignal_ReachesAPersonAddressedByActor_EvenWhenTheRequestHasNoTenant()
    {
        using var _ = _broker.Subscribe(LiveSignalScope.ForActor(new PlatformActorId(Actor)), s => { _heard.Add(s); return Task.CompletedTask; });
        var requested = (NotificationRequested)TheFourEvents(tenant: null).First();
        var message = MessageOf(requested, tenant: null);

        await InboxHandler().HandleAsync(message, CancellationToken.None);

        Assert.Equal([new LiveSignal(LiveSignalKind.InboxChanged, message.Id)], _heard);
    }

    // A client ref is a studio's row and has no meaning without the studio: no tenant, nobody to tell — and no throw.
    [Fact]
    public async Task TheInboxSignal_IsDropped_ForAClientRefWithNoTenant_WithoutThrowing()
    {
        using var _ = _broker.Subscribe(LiveSignalScope.ForActor(new PlatformActorId(Actor)), s => { _heard.Add(s); return Task.CompletedTask; });
        var requested = new NotificationRequested(null, NotificationId.New(), NotificationChannel.Email, "booking.confirmed", $"client:{ClientId}", Now, "b-1");

        await InboxHandler().HandleAsync(MessageOf(requested, tenant: null), CancellationToken.None);

        Assert.Empty(_heard);
        await _subjects.DidNotReceiveWithAnyArgs().ResolveClientAsync(default, default, default);
    }

    private static UnreadNotificationRef Unread(string template, Guid? tenant) =>
        new(Guid.NewGuid(), tenant, template, Guid.NewGuid().ToString(), null);

    // A request with no studio is actor-scoped by nature: a tenant-scoped feed cell (a studio's bookings) must not count it, an actor-scoped one may.
    // The control is the same template filed under the reader's studio, which is counted.
    [Fact]
    public void AnUnreadWithoutATenant_IsNotCountedOnAStudiosCell_ButAStudioOnesIs()
    {
        var withoutTenant = Unread("payment.host_received", tenant: null);
        var withTenant = Unread("payment.host_received", tenant: Studio.Value);
        var cell = FeedNotificationCells.CellOf(withTenant)!;

        var counted = FeedNotificationCells.On(cell, [withoutTenant, withTenant], Studio.Value);

        Assert.Equal([withTenant], counted);
    }

    [Fact]
    public void AnUnreadWithoutATenant_IsCountedOnAnActorScopedCell_ForAReaderWithNoTenant()
    {
        var withoutTenant = Unread(SessionInterestRequestedNotificationHandler.TemplateKey, tenant: null);
        var cell = FeedNotificationCells.CellOf(withoutTenant)!;

        var counted = FeedNotificationCells.On(cell, [withoutTenant], tenantId: null);

        Assert.Equal([withoutTenant], counted);
    }
}
