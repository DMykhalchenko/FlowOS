using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

public sealed class SetTeacherClientVisibilityHandlerTests
{
    [Fact]
    public async Task HandleAsync_NoExistingRelationship_Throws()
    {
        var repository = new FakeTeacherClientRepository();
        var handler = new SetTeacherClientVisibilityHandler(repository);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new SetTeacherClientVisibilityCommand(PlatformActorId.New(), PlatformActorId.New(), Hidden: true),
            CancellationToken.None));

        Assert.Equal("relationships.no_client_relationship", ex.Message);
    }
}
