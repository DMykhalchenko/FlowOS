using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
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

    // #7426 (DEC-254 D21-N2/N4) — an instructor created from the wizard sheet «Хто веде» or the import
    // sheet «Немає серед викладачів…» is selectable AT ONCE: the create command and the roster read share
    // the tenant's store, so the newly minted unlinked row appears in the picker with no linked account.
    [Fact]
    public async Task CreatedInstructor_IsReturnedBy_GetStudioInstructors_AtOnce()
    {
        await new CreateStudioInstructorHandler(_repository)
            .HandleAsync(new CreateStudioInstructorCommand(_tenant, "Нова інструкторка"), CancellationToken.None);

        var result = await new GetStudioInstructorsHandler(_repository)
            .HandleAsync(new GetStudioInstructorsQuery(_tenant), CancellationToken.None);

        var created = Assert.Single(result);
        Assert.Equal("Нова інструкторка", created.DisplayName);
        Assert.Null(created.LinkedActorId);
    }
}
