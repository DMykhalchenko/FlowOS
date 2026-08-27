using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// DEC-097 — "the relationship" is a DERIVED read over the append-only chain, never a stored state.
public sealed class GetClientRelationshipsForTeacherHandlerTests
{
    [Fact]
    public async Task HandleAsync_GroupsActsByClient_DerivesStartedAndLastAndCount()
    {
        var teacher = PlatformActorId.New();
        var client = PlatformActorId.New();
        var repository = new FakeTeacherClientRepository();
        var append = new AppendTeacherClientActHandler(repository);
        var t0 = DateTimeOffset.UtcNow.AddDays(-10);
        var t1 = DateTimeOffset.UtcNow;

        await append.HandleAsync(
            new AppendTeacherClientActCommand(teacher, client, TeacherClientActRole.Teacher, Guid.NewGuid(), t0, "Оля"),
            CancellationToken.None);
        await append.HandleAsync(
            new AppendTeacherClientActCommand(teacher, client, TeacherClientActRole.Teacher, Guid.NewGuid(), t1, "Оля"),
            CancellationToken.None);

        var handler = new GetClientRelationshipsForTeacherHandler(repository);
        var result = await handler.HandleAsync(new GetClientRelationshipsForTeacherQuery(teacher), CancellationToken.None);

        var summary = Assert.Single(result);
        Assert.Equal(client, summary.ClientActorId);
        Assert.Equal(t0, summary.RelationshipStartedAt);
        Assert.Equal(t1, summary.LastActAt);
        Assert.Equal(2, summary.ActCount);
        Assert.Equal("Оля", summary.DisplayLabel);
    }

    // INV-REL-003 — isolation-by-construction: a different teacher's chain never appears.
    [Fact]
    public async Task HandleAsync_OnlyReturnsThisTeachersActs()
    {
        var teacherA = PlatformActorId.New();
        var teacherB = PlatformActorId.New();
        var repository = new FakeTeacherClientRepository();
        var append = new AppendTeacherClientActHandler(repository);

        await append.HandleAsync(
            new AppendTeacherClientActCommand(teacherA, PlatformActorId.New(), TeacherClientActRole.Teacher, Guid.NewGuid(), DateTimeOffset.UtcNow, "A's client"),
            CancellationToken.None);
        await append.HandleAsync(
            new AppendTeacherClientActCommand(teacherB, PlatformActorId.New(), TeacherClientActRole.Teacher, Guid.NewGuid(), DateTimeOffset.UtcNow, "B's client"),
            CancellationToken.None);

        var handler = new GetClientRelationshipsForTeacherHandler(repository);
        var result = await handler.HandleAsync(new GetClientRelationshipsForTeacherQuery(teacherA), CancellationToken.None);

        Assert.Single(result);
    }

    [Fact]
    public async Task HandleAsync_HiddenClient_ExcludedByDefault_IncludedWhenAsked()
    {
        var teacher = PlatformActorId.New();
        var client = PlatformActorId.New();
        var repository = new FakeTeacherClientRepository();
        var append = new AppendTeacherClientActHandler(repository);
        await append.HandleAsync(
            new AppendTeacherClientActCommand(teacher, client, TeacherClientActRole.Teacher, Guid.NewGuid(), DateTimeOffset.UtcNow, "Оля"),
            CancellationToken.None);
        await new SetTeacherClientVisibilityHandler(repository).HandleAsync(
            new SetTeacherClientVisibilityCommand(teacher, client, Hidden: true), CancellationToken.None);

        var handler = new GetClientRelationshipsForTeacherHandler(repository);

        var defaultResult = await handler.HandleAsync(new GetClientRelationshipsForTeacherQuery(teacher), CancellationToken.None);
        var includingHidden = await handler.HandleAsync(new GetClientRelationshipsForTeacherQuery(teacher, IncludeHidden: true), CancellationToken.None);

        Assert.Empty(defaultResult);
        Assert.Single(includingHidden);
    }
}
