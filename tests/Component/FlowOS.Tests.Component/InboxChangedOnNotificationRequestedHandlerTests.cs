using System.Text.Json;
using FlowOS.BuildingBlocks.Application.LiveSignals;
using FlowOS.BuildingBlocks.Application.Privacy;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Web.LiveSignals;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #7452 (A3) — the first consumer: a notification was requested for a person → their «Вхідні» changed. The rule that
// matters most is the last one: the handler never throws, because OutboxDrainer wraps all of one message's subscribers
// in one try/catch and the notification itself is delivered by another of them.
public sealed class InboxChangedOnNotificationRequestedHandlerTests
{
    private static readonly Guid Actor = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ClientId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly TenantId Studio = new(Guid.Parse("33333333-3333-3333-3333-333333333333"));

    private readonly LiveSignalBroker _broker = new(NullLogger<LiveSignalBroker>.Instance);
    private readonly IPersonalDataSubjectResolver _subjects = Substitute.For<IPersonalDataSubjectResolver>();
    private readonly List<LiveSignal> _heard = [];

    private InboxChangedOnNotificationRequestedHandler Handler() =>
        new(_broker, _subjects, NullLogger<InboxChangedOnNotificationRequestedHandler>.Instance);

    private IDisposable Listen(Guid actor) =>
        _broker.Subscribe(LiveSignalScope.ForActor(new PlatformActorId(actor)), s => { _heard.Add(s); return Task.CompletedTask; });

    private static OutboxMessage Message(string recipientRef, TenantId? tenant = null) => OutboxMessage.For(
        tenant ?? Studio,
        typeof(NotificationRequested).FullName!,
        JsonSerializer.Serialize(new { TenantId = Studio.Value, RecipientRef = recipientRef, TemplateKey = "booking.confirmed" }),
        DateTimeOffset.UtcNow);

    [Fact]
    public void ItReadsTheEventThatCarriesTheRecipient()
        => Assert.Equal("FlowOS.Modules.Notifications.Domain.Events.NotificationRequested", Handler().EventType);

    [Fact]
    public async Task ForAnActorRecipient_ThatPersonsInboxIsSignalled()
    {
        using var _ = Listen(Actor);
        var message = Message($"actor:{Actor}");

        await Handler().HandleAsync(message, CancellationToken.None);

        Assert.Equal([new LiveSignal(LiveSignalKind.InboxChanged, message.Id)], _heard);
    }

    // A client ref is a studio's row for a person; the signal goes to the ACCOUNT behind it.
    [Fact]
    public async Task ForAClientRecipient_TheAccountBehindTheClientIsSignalled()
    {
        _subjects.ResolveClientAsync(Studio, ClientId, Arg.Any<CancellationToken>()).Returns(new PlatformActorId(Actor));
        using var _ = Listen(Actor);

        await Handler().HandleAsync(Message($"client:{ClientId}"), CancellationToken.None);

        Assert.Single(_heard);
    }

    // A client with no account has no screen open: there is nobody to tell.
    [Fact]
    public async Task ForAClientWithNoAccount_NothingIsSignalled()
    {
        _subjects.ResolveClientAsync(Studio, ClientId, Arg.Any<CancellationToken>()).Returns((PlatformActorId?)null);
        using var _ = Listen(Actor);

        await Handler().HandleAsync(Message($"client:{ClientId}"), CancellationToken.None);

        Assert.Empty(_heard);
    }

    // The control of the rule that a signal goes to the right person: someone else's screen hears nothing.
    [Fact]
    public async Task AnotherPersonsScreen_HearsNothing()
    {
        using var _ = Listen(Guid.NewGuid());

        await Handler().HandleAsync(Message($"actor:{Actor}"), CancellationToken.None);

        Assert.Empty(_heard);
    }

    [Theory]
    [InlineData("")]
    [InlineData("nobody")]
    [InlineData("actor:not-a-guid")]
    public async Task ARecipientItCannotRead_IsSkippedWithoutThrowing(string recipientRef)
    {
        using var _ = Listen(Actor);

        await Handler().HandleAsync(Message(recipientRef), CancellationToken.None);

        Assert.Empty(_heard);
    }

    [Fact]
    public async Task APayloadThatIsNotJson_IsSkippedWithoutThrowing()
    {
        var message = OutboxMessage.For(Studio, typeof(NotificationRequested).FullName!, "not json at all", DateTimeOffset.UtcNow);

        await Handler().HandleAsync(message, CancellationToken.None);

        Assert.Empty(_heard);
    }

    // Best-effort: a resolver that fails costs a screen a live update, never the notification — so it must not throw.
    [Fact]
    public async Task WhenTheResolverFails_NothingIsThrown_AndNothingIsSignalled()
    {
        _subjects.ResolveClientAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns<PlatformActorId?>(_ => throw new InvalidOperationException("crm is down"));
        using var _ = Listen(Actor);

        await Handler().HandleAsync(Message($"client:{ClientId}"), CancellationToken.None);

        Assert.Empty(_heard);
    }

    [Fact]
    public async Task ABrokenScreen_DoesNotMakeTheHandlerThrow()
    {
        using var broken = _broker.Subscribe(
            LiveSignalScope.ForActor(new PlatformActorId(Actor)), _ => throw new InvalidOperationException("a screen crashed"));

        await Handler().HandleAsync(Message($"actor:{Actor}"), CancellationToken.None);
    }

    [Fact]
    public async Task Cancellation_IsNotSwallowed()
    {
        _subjects.ResolveClientAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns<PlatformActorId?>(_ => throw new OperationCanceledException());
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Handler().HandleAsync(Message($"client:{ClientId}"), cts.Token));
    }
}
