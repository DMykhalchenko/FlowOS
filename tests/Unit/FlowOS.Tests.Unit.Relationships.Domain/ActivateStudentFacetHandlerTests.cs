using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Domain.Events;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

public sealed class ActivateStudentFacetHandlerTests
{
    [Fact]
    public async Task HandleAsync_NewActor_ProvisionesProfileAndRaisesEvent()
    {
        var actorId = PlatformActorId.New();
        var repo = new FakeStudentProfileRepository();
        var handler = new ActivateStudentFacetHandler(repo);

        var dto = await handler.HandleAsync(
            new ActivateStudentFacetCommand(actorId, "Alice"),
            CancellationToken.None);

        Assert.Equal("Alice", dto.DisplayName);
        Assert.Equal("Active", dto.Status);
        Assert.True(repo.SaveChangesCalled);

        var profile = await repo.FindByActorAsync(actorId, CancellationToken.None);
        Assert.NotNull(profile);
        var evt = Assert.Single(profile.DomainEvents);
        Assert.IsType<StudentProfileProvisioned>(evt);
    }

    [Fact]
    public async Task HandleAsync_ExistingActor_IsIdempotent()
    {
        var actorId = PlatformActorId.New();
        var repo = new FakeStudentProfileRepository();
        var handler = new ActivateStudentFacetHandler(repo);

        var first = await handler.HandleAsync(
            new ActivateStudentFacetCommand(actorId, "Bob"),
            CancellationToken.None);
        var second = await handler.HandleAsync(
            new ActivateStudentFacetCommand(actorId, "Bob"),
            CancellationToken.None);

        Assert.Equal(first.Id, second.Id);
    }

    [Fact]
    public async Task HandleAsync_DoesNotCheckMasteryOrTier()
    {
        // RES-007: activation does not gate on mastery level or tier.
        // Verified structurally — the command has no mastery/tier input and succeeds with bare actor + name.
        var repo = new FakeStudentProfileRepository();
        var handler = new ActivateStudentFacetHandler(repo);

        var dto = await handler.HandleAsync(
            new ActivateStudentFacetCommand(PlatformActorId.New(), "Eve"),
            CancellationToken.None);

        Assert.Equal("Active", dto.Status);
    }
}
