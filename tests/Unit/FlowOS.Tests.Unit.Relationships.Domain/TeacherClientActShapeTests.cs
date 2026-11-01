using FlowOS.Modules.Relationships.Domain.Aggregates;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

public sealed class TeacherClientActShapeTests
{
    // DEC-278 item 3: the studio of a class is read at display by OccurrenceRef, so the chain row itself does not change
    // (INV-REL-003, INV-REL-005): no tenant, no studio, no name on it.
    [Fact]
    public void TheChainRowCarriesNoTenantAndNoStudio()
    {
        var members = typeof(TeacherClientAct).GetProperties().Select(p => p.Name).Order().ToArray();

        Assert.Equal(
            ["ActorId", "ClientActorId", "DomainEvents", "EdgeKind", "Id", "OccurredAtUtc", "OccurrenceRef", "TeacherId"],
            members);
    }
}
