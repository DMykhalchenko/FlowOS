using System.Text.Json;
using FlowOS.BuildingBlocks.Application.LiveSignals;
using FlowOS.BuildingBlocks.Application.Privacy;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Web.LiveSignals;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X32 — a notification that has a sound tells the recipient's open screens, as a signal KIND per sound. Like the inbox handler, it never throws: it is one subscriber among several of the same outbox message.
public sealed class EventSoundOnNotificationRequestedHandlerTests
{
    private static readonly Guid Actor = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ClientId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly TenantId Studio = new(Guid.Parse("33333333-3333-3333-3333-333333333333"));

    private readonly LiveSignalBroker _broker = new(NullLogger<LiveSignalBroker>.Instance);
    private readonly IPersonalDataSubjectResolver _subjects = Substitute.For<IPersonalDataSubjectResolver>();
    private readonly List<LiveSignal> _heard = [];

    private EventSoundOnNotificationRequestedHandler Handler() =>
        new(_broker, _subjects, NullLogger<EventSoundOnNotificationRequestedHandler>.Instance);

    private IDisposable Listen(Guid actor) =>
        _broker.Subscribe(LiveSignalScope.ForActor(new PlatformActorId(actor)), s => { _heard.Add(s); return Task.CompletedTask; });

    // The channel is serialized by the outbox the way the event is, as its name or its number; both must read.
    private static OutboxMessage Message(string templateKey, string recipientRef, object channel) => OutboxMessage.For(
        Studio,
        typeof(NotificationRequested).FullName!,
        JsonSerializer.Serialize(new { TenantId = Studio.Value, RecipientRef = recipientRef, TemplateKey = templateKey, Channel = channel }),
        new DateTimeOffset(2026, 11, 24, 12, 0, 0, TimeSpan.Zero));

    [Theory]
    [InlineData("payment.host_received", LiveSignalKind.SoundPayment)]
    [InlineData("booking.host_notified", LiveSignalKind.SoundBooking)]
    [InlineData("booking.reminder.upcoming", LiveSignalKind.SoundAttention)]
    public async Task ASoundedMatter_SignalsTheRecipientWithTheKindOfItsSound(string key, LiveSignalKind kind)
    {
        using var _ = Listen(Actor);
        var message = Message(key, $"actor:{Actor}", "WebPush");

        await Handler().HandleAsync(message, CancellationToken.None);

        Assert.Equal([new LiveSignal(kind, message.Id)], _heard);
    }

    [Fact]
    public async Task TheChannelMayBeANumber_AsTheOutboxCanWriteIt()
    {
        using var _ = Listen(Actor);

        await Handler().HandleAsync(Message("booking.class_new_time", $"actor:{Actor}", 5), CancellationToken.None);

        Assert.Single(_heard);
        Assert.Equal(LiveSignalKind.SoundAttention, _heard[0].Kind);
    }

    [Fact]
    public async Task AChangeThatStaysInTheApp_HasNoSound()
    {
        using var _ = Listen(Actor);

        await Handler().HandleAsync(Message("booking.class_new_time", $"actor:{Actor}", "InApp"), CancellationToken.None);

        Assert.Empty(_heard);
    }

    [Theory]
    [InlineData("booking.confirmed")]
    [InlineData("attendance.class.closed")]
    [InlineData("unknown.key")]
    public async Task AMatterWithNoSound_SignalsNothing(string key)
    {
        using var _ = Listen(Actor);

        await Handler().HandleAsync(Message(key, $"actor:{Actor}", "WebPush"), CancellationToken.None);

        Assert.Empty(_heard);
    }

    [Fact]
    public async Task AClientRecipient_IsResolvedToTheAccountBehindIt_AndAClientWithNoAccountHearsNothing()
    {
        _subjects.ResolveClientAsync(Studio, ClientId, Arg.Any<CancellationToken>()).Returns(new PlatformActorId(Actor));
        using var _ = Listen(Actor);
        await Handler().HandleAsync(Message("payment.host_received", $"client:{ClientId}", "WebPush"), CancellationToken.None);
        Assert.Single(_heard);

        _heard.Clear();
        _subjects.ResolveClientAsync(Studio, ClientId, Arg.Any<CancellationToken>()).Returns((PlatformActorId?)null);
        await Handler().HandleAsync(Message("payment.host_received", $"client:{ClientId}", "WebPush"), CancellationToken.None);
        Assert.Empty(_heard);
    }

    [Fact]
    public async Task ABrokenPayload_NeverThrows()
    {
        var broken = OutboxMessage.For(Studio, typeof(NotificationRequested).FullName!, "{ not json", new DateTimeOffset(2026, 11, 24, 12, 0, 0, TimeSpan.Zero));

        await Handler().HandleAsync(broken, CancellationToken.None);

        Assert.Empty(_heard);
    }

    [Fact]
    public void TheEventReadIsNotificationRequested() =>
        Assert.Equal(typeof(NotificationRequested).FullName, Handler().EventType);
}
