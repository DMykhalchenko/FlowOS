using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

public sealed class AppendTeacherClientActHandlerTests
{
    [Fact]
    public async Task HandleAsync_FirstAct_AppendsRowAndProvisionsProfile()
    {
        var teacher = PlatformActorId.New();
        var client = PlatformActorId.New();
        var occurrenceRef = Guid.NewGuid();
        var repository = new FakeTeacherClientRepository();
        var handler = new AppendTeacherClientActHandler(repository);

        await handler.HandleAsync(
            new AppendTeacherClientActCommand(teacher, client, TeacherClientActRole.Teacher, occurrenceRef, DateTimeOffset.UtcNow, "Оля"),
            CancellationToken.None);

        Assert.Single(repository.Acts);
        Assert.Single(repository.Profiles);
        Assert.Equal("Оля", repository.Profiles[0].DisplayLabel);
    }

    // DEC-097 — idempotent append: a retry of the same (teacher, client, occurrence) is a no-op, so
    // an outbox redelivery never double-counts the chain.
    [Fact]
    public async Task HandleAsync_SameTriple_IsIdempotent()
    {
        var teacher = PlatformActorId.New();
        var client = PlatformActorId.New();
        var occurrenceRef = Guid.NewGuid();
        var repository = new FakeTeacherClientRepository();
        var handler = new AppendTeacherClientActHandler(repository);
        var command = new AppendTeacherClientActCommand(
            teacher, client, TeacherClientActRole.Teacher, occurrenceRef, DateTimeOffset.UtcNow, "Оля");

        await handler.HandleAsync(command, CancellationToken.None);
        await handler.HandleAsync(command, CancellationToken.None);

        Assert.Single(repository.Acts);
        Assert.Single(repository.Profiles);
    }

    [Fact]
    public async Task HandleAsync_SecondOccurrence_AppendsSecondActWithoutNewProfile()
    {
        var teacher = PlatformActorId.New();
        var client = PlatformActorId.New();
        var repository = new FakeTeacherClientRepository();
        var handler = new AppendTeacherClientActHandler(repository);

        await handler.HandleAsync(
            new AppendTeacherClientActCommand(teacher, client, TeacherClientActRole.Teacher, Guid.NewGuid(), DateTimeOffset.UtcNow, "Оля"),
            CancellationToken.None);
        await handler.HandleAsync(
            new AppendTeacherClientActCommand(teacher, client, TeacherClientActRole.Teacher, Guid.NewGuid(), DateTimeOffset.UtcNow, "Ignored"),
            CancellationToken.None);

        Assert.Equal(2, repository.Acts.Count);
        Assert.Single(repository.Profiles);
        // DisplayLabel is a first-contact-only snapshot — never re-synced on a later act.
        Assert.Equal("Оля", repository.Profiles[0].DisplayLabel);
    }
}
