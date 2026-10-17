using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Application;

// #7327 (D14-T5) - «Усі прийшли» through the application layer: the occurrence is read in the host's own tenant, so another
// studio's host reaches nothing and learns nothing but «not found».
public sealed class MarkAllPresentHandlerTests
{
    private static TrustSubjectRef ASubject() => TrustSubjectRef.From(PlatformActorId.New());

    private readonly FakeActOccurrenceRepository _repository = new();
    private readonly TenantId _tenant = TenantId.New();
    private readonly TrustSubjectRef _host = ASubject();

    private async Task<ActOccurrence> SeedAsync(int students)
    {
        var occurrence = ActOccurrence.Open(_tenant, SlotId.New(), _host, DateTimeOffset.UtcNow.AddHours(1));
        for (var i = 0; i < students; i++)
            occurrence.ExpectPart(ActRole.Student, ASubject());
        occurrence.ClearDomainEvents();
        await _repository.AddAsync(occurrence, default);
        return occurrence;
    }

    [Fact]
    public async Task TheConductor_MarksEveryPendingStudent_AndGetsTheCount()
    {
        var occurrence = await SeedAsync(3);

        var marked = await new MarkAllPresentHandler(_repository)
            .HandleAsync(new MarkAllPresentCommand(_tenant, occurrence.Id, _host), default);

        Assert.Equal(3, marked);
        Assert.All(occurrence.Parts.Where(p => p.Role == ActRole.Student), p => Assert.Equal(PartFulfilment.Present, p.Fulfilment));
    }

    [Fact]
    public async Task APressTwice_IsSafe_TheSecondMarksNothing()
    {
        var occurrence = await SeedAsync(2);
        var handler = new MarkAllPresentHandler(_repository);
        await handler.HandleAsync(new MarkAllPresentCommand(_tenant, occurrence.Id, _host), default);

        var again = await handler.HandleAsync(new MarkAllPresentCommand(_tenant, occurrence.Id, _host), default);

        Assert.Equal(0, again);
    }

    [Fact]
    public async Task AnotherStudiosHost_CannotReachTheOccurrence()
    {
        var occurrence = await SeedAsync(2);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new MarkAllPresentHandler(_repository)
            .HandleAsync(new MarkAllPresentCommand(TenantId.New(), occurrence.Id, ASubject()), default));

        Assert.Equal("act.occurrence_not_found", ex.Message);
        Assert.All(occurrence.Parts.Where(p => p.Role == ActRole.Student), p => Assert.Equal(PartFulfilment.Pending, p.Fulfilment));
    }

    // Conduct belongs to the class's teacher once one is named, and is refused to anyone else, the host included (DEC-147).
    [Fact]
    public async Task SomebodyWhoDoesNotConduct_IsRefused_AndNothingChanges()
    {
        var teacher = ASubject();
        var occurrence = ActOccurrence.Open(_tenant, SlotId.New(), _host, DateTimeOffset.UtcNow.AddHours(1), conductor: teacher);
        occurrence.ExpectPart(ActRole.Student, ASubject());
        occurrence.ClearDomainEvents();
        await _repository.AddAsync(occurrence, default);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new MarkAllPresentHandler(_repository)
            .HandleAsync(new MarkAllPresentCommand(_tenant, occurrence.Id, _host), default));

        Assert.Equal("act.not_conductor", ex.Message);
        Assert.All(occurrence.Parts.Where(p => p.Role == ActRole.Student), p => Assert.Equal(PartFulfilment.Pending, p.Fulfilment));

        var marked = await new MarkAllPresentHandler(_repository)
            .HandleAsync(new MarkAllPresentCommand(_tenant, occurrence.Id, teacher), default);
        Assert.Equal(1, marked);
    }
}
