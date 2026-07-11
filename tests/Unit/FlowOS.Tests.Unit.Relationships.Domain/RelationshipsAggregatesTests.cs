using FlowOS.Modules.Relationships.Domain.Aggregates;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

public sealed class RelationshipsAggregatesTests
{
    // Anti-gaming EDGE-001: student↔student signals are forbidden. At the Relationships layer there is
    // no StudentStudentEdge aggregate by design. Relocated from StudentTeacherEdgeTests when the
    // student→teacher follow leg was retired (#2191) — follow now lives on the type-agnostic FollowEdge,
    // and the directed relationship edge that remains is the teacher→student trust edge.
    [Fact]
    public void ForbiddenAndRetiredEdgeAggregates_DoNotExist_InTheDomainAssembly()
    {
        var edgeTypes = typeof(FollowEdge).Assembly
            .GetTypes()
            .Where(t => t.Namespace == "FlowOS.Modules.Relationships.Domain.Aggregates")
            .Select(t => t.Name)
            .ToHashSet();

        Assert.Contains("TeacherStudentEdge", edgeTypes);
        Assert.Contains("FollowEdge", edgeTypes);
        // Never existed (anti-gaming).
        Assert.DoesNotContain("StudentStudentEdge", edgeTypes);
        // Retired in #2191 — follow converged onto FollowEdge.
        Assert.DoesNotContain("StudentTeacherEdge", edgeTypes);
    }
}
