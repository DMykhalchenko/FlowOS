using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #3261 — the roster read behind the create/edit class form's required Викладач select.
public sealed class GetStudioInstructorsHandlerTests
{
    private readonly FakeStudioInstructorRepository _repository = new();
    private readonly TenantId _tenant = TenantId.New();
    private readonly TenantId _otherTenant = TenantId.New();

    [Fact]
    public async Task Handle_ReturnsOnlyTheAskingTenantsInstructors()
    {
        await _repository.AddAsync(StudioInstructor.Create(_tenant, "Олена"), CancellationToken.None);
        await _repository.AddAsync(StudioInstructor.Create(_otherTenant, "Чужий викладач"), CancellationToken.None);

        var result = await new GetStudioInstructorsHandler(_repository)
            .HandleAsync(new GetStudioInstructorsQuery(_tenant), CancellationToken.None);

        Assert.Equal(["Олена"], result.Select(i => i.DisplayName));
    }

    // The select is a required field: a tenant that has nobody must get an empty list rather than a
    // borrowed one, because that emptiness is exactly what makes the page offer to add an instructor.
    [Fact]
    public async Task Handle_ReturnsEmpty_WhenTheTenantHasNoInstructors()
    {
        await _repository.AddAsync(StudioInstructor.Create(_otherTenant, "Чужий викладач"), CancellationToken.None);

        var result = await new GetStudioInstructorsHandler(_repository)
            .HandleAsync(new GetStudioInstructorsQuery(_tenant), CancellationToken.None);

        Assert.Empty(result);
    }
}
