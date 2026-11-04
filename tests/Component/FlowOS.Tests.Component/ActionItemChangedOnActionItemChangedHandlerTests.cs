using System.Text.Json;
using FlowOS.BuildingBlocks.Application.LiveSignals;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Application.Privacy;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Web.LiveSignals;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #8467 — an action item opened, resolved or expired → the screens of the person (or the space) it is addressed to re-read.
// Best-effort like its sibling: the handler never throws, because it is one of several subscribers of one outbox message.
public sealed class ActionItemChangedOnActionItemChangedHandlerTests
{
    private static readonly Guid Actor = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ClientId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly TenantId Studio = new(Guid.Parse("33333333-3333-3333-3333-333333333333"));

    private readonly LiveSignalBroker _broker = new(NullLogger<LiveSignalBroker>.Instance);
    private readonly IPersonalDataSubjectResolver _subjects = Substitute.For<IPersonalDataSubjectResolver>();
    private readonly ISpaceAuthority _authority = Substitute.For<ISpaceAuthority>();
    private readonly List<LiveSignal> _heard = [];

    private ActionItemChangedOnActionItemChangedHandler Handler() =>
        new(_broker, _subjects, _authority, NullLogger<ActionItemChangedOnActionItemChangedHandler>.Instance);

    private IDisposable Listen(LiveSignalScope scope) =>
        _broker.Subscribe(scope, s => { _heard.Add(s); return Task.CompletedTask; });

    private static LiveSignalScope Person(Guid actor) => LiveSignalScope.ForActor(new PlatformActorId(actor));

    private static OutboxMessage Message(string recipientRef, ActionItemId id, ActionItemChange change = ActionItemChange.Resolved, TenantId? tenant = null) => OutboxMessage.For(
        Studio,
        typeof(ActionItemChanged).FullName!,
        JsonSerializer.Serialize(new ActionItemChanged(tenant ?? Studio, id, recipientRef, change, DateTimeOffset.UtcNow)),
        DateTimeOffset.UtcNow);

    [Fact]
    public void ItReadsTheEventTheItemRaises()
        => Assert.Equal("FlowOS.Modules.Notifications.Domain.Events.ActionItemChanged", Handler().EventType);

    [Theory]
    [InlineData(ActionItemChange.Opened)]
    [InlineData(ActionItemChange.Resolved)]
    [InlineData(ActionItemChange.Expired)]
    public async Task ForAnActorRecipient_ThatPersonIsSignalled_WhateverTheChange(ActionItemChange change)
    {
        using var _ = Listen(Person(Actor));
        var id = ActionItemId.New();

        await Handler().HandleAsync(Message($"actor:{Actor}", id, change), CancellationToken.None);

        Assert.Equal([new LiveSignal(LiveSignalKind.ActionItemChanged, id.Value)], _heard);
    }

    [Fact]
    public async Task ForASpaceRecipient_TheAdministratorsOwnScopesAreSignalled_NotTheTenantScope()
    {
        var admin = new PlatformActorId(Actor);
        _authority.GetOwnersAndAdminsAsync(Studio, Arg.Any<CancellationToken>()).Returns([admin]);
        using var tenant = Listen(LiveSignalScope.ForTenant(Studio));
        using var person = Listen(LiveSignalScope.ForActor(admin));
        using var stranger = Listen(Person(Guid.NewGuid()));

        await Handler().HandleAsync(Message($"space:{Studio.Value}", ActionItemId.New()), CancellationToken.None);

        Assert.Single(_heard);
        Assert.Equal(LiveSignalKind.ActionItemChanged, _heard[0].Kind);
    }

    [Fact]
    public async Task ForAClientRecipient_TheAccountBehindTheClientIsSignalled()
    {
        _subjects.ResolveClientAsync(Studio, ClientId, Arg.Any<CancellationToken>()).Returns(new PlatformActorId(Actor));
        using var _ = Listen(Person(Actor));

        await Handler().HandleAsync(Message($"client:{ClientId}", ActionItemId.New()), CancellationToken.None);

        Assert.Single(_heard);
    }

    [Fact]
    public async Task AClientWithNoAccount_HasNoScreenToTell()
    {
        _subjects.ResolveClientAsync(Studio, ClientId, Arg.Any<CancellationToken>()).Returns((PlatformActorId?)null);
        using var _ = Listen(Person(Actor));

        await Handler().HandleAsync(Message($"client:{ClientId}", ActionItemId.New()), CancellationToken.None);

        Assert.Empty(_heard);
    }

    // The control of the scoping rule: someone else's screen hears nothing.
    [Fact]
    public async Task AnotherPersonsScreen_HearsNothing()
    {
        using var _ = Listen(Person(Guid.NewGuid()));

        await Handler().HandleAsync(Message($"actor:{Actor}", ActionItemId.New()), CancellationToken.None);

        Assert.Empty(_heard);
    }

    [Theory]
    [InlineData("")]
    [InlineData("nobody")]
    [InlineData("actor:not-a-guid")]
    [InlineData("space:not-a-guid")]
    public async Task ARecipientItCannotRead_IsSkippedWithoutThrowing(string recipientRef)
    {
        using var _ = Listen(Person(Actor));

        await Handler().HandleAsync(Message(recipientRef, ActionItemId.New()), CancellationToken.None);

        Assert.Empty(_heard);
    }

    [Fact]
    public async Task APayloadThatIsNotJson_IsSkippedWithoutThrowing()
    {
        var message = OutboxMessage.For(Studio, typeof(ActionItemChanged).FullName!, "not json at all", DateTimeOffset.UtcNow);

        await Handler().HandleAsync(message, CancellationToken.None);

        Assert.Empty(_heard);
    }

    [Fact]
    public async Task ABrokenScreen_DoesNotMakeTheHandlerThrow()
    {
        using var broken = _broker.Subscribe(Person(Actor), _ => throw new InvalidOperationException("a screen crashed"));

        await Handler().HandleAsync(Message($"actor:{Actor}", ActionItemId.New()), CancellationToken.None);
    }
}
