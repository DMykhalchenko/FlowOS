// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.CRM.Domain.Events;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Web.Relationships;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #7481 — the teacher's one-time copy of a client's first name goes with the client. The payload is built by the same serializer call the outbox
// interceptor uses, so a drift in the erasing event's shape fails here and not in production.
public sealed class TeacherClientProfileErasureHandlerTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 11, 16, 9, 0, 0, TimeSpan.Zero);

    private static (TeacherClientProfileErasureHandler Handler, ITeacherClientRepository Repo) Build(params TeacherClientProfile[] profiles)
    {
        var repo = Substitute.For<ITeacherClientRepository>();
        repo.FindProfilesByClientActorAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<TeacherClientProfile>>(profiles.Where(p => p.ClientActorId == call.Arg<PlatformActorId>()).ToList()));
        var services = new ServiceCollection();
        services.AddSingleton(repo);
        services.AddScoped<ScrubTeacherClientProfilesHandler>();
        return (new TeacherClientProfileErasureHandler(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>()), repo);
    }

    private static OutboxMessage Message(PlatformActorId? actor)
    {
        var evt = new ClientDataErased(Studio, new FlowOS.Modules.CRM.Domain.ValueObjects.ClientId(Guid.NewGuid()), Now, actor);
        return OutboxMessage.For(Studio, evt.GetType().FullName!, JsonSerializer.Serialize(evt, evt.GetType()), Now);
    }

    [Fact]
    public void TheHandler_SubscribesToTheRealEventTypeName()
        => Assert.Equal(typeof(ClientDataErased).FullName, Build().Handler.EventType);

    [Fact]
    public async Task AnErasedClientWithAnActor_EmptiesTheTeachersLabel_AndRedeliveryDoesNothingMore()
    {
        var actor = PlatformActorId.New();
        var profile = TeacherClientProfile.ProvisionOnFirstContact(PlatformActorId.New(), actor, "Оля", Now);
        var (handler, repo) = Build(profile);

        await handler.HandleAsync(Message(actor), CancellationToken.None);
        await handler.HandleAsync(Message(actor), CancellationToken.None);

        Assert.Null(profile.DisplayLabel);
        await repo.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AClientWithoutALinkedActor_DoesNothing()
    {
        var profile = TeacherClientProfile.ProvisionOnFirstContact(PlatformActorId.New(), PlatformActorId.New(), "Оля", Now);
        var (handler, repo) = Build(profile);

        await handler.HandleAsync(Message(null), CancellationToken.None);

        Assert.Equal("Оля", profile.DisplayLabel);
        await repo.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnUnreadableErasure_Throws_InsteadOfSkippingARealErasure()
    {
        var (handler, _) = Build();
        var unreadable = OutboxMessage.For(Studio, typeof(ClientDataErased).FullName!, "{}", Now);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(unreadable, CancellationToken.None));

        Assert.Equal("outbox.client_data_erased_unreadable", ex.Message);
    }
}
