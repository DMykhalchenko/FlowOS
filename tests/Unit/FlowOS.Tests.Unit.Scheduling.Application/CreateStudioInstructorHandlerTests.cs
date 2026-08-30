// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #4733 — the manual "+ Додати" create form had zero duplicate check, and nothing at the DB level
// catches it either (no unique constraint on DisplayName). A host resubmitting the same name — a
// retry, a repeated visit — got a second, third, fourth unlinked placeholder row with the identical
// name; both the roster and the new-slot instructor picker render every one of them unfiltered.
// Confirmed on staging: four "Дар'я" rows in scheduling.studio_instructors, all LinkedActorId = null.
public sealed class CreateStudioInstructorHandlerTests
{
    private readonly FakeStudioInstructorRepository _repository = new();
    private readonly TenantId _tenant = TenantId.New();

    [Fact]
    public async Task HandleAsync_RefusesADuplicateName_AgainstAnExistingUnlinkedPlaceholder()
    {
        await _repository.AddAsync(StudioInstructor.Create(_tenant, "Дар'я"), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new CreateStudioInstructorHandler(_repository)
                .HandleAsync(new CreateStudioInstructorCommand(_tenant, "Дар'я"), CancellationToken.None));

        Assert.Equal("scheduling.instructor_duplicate_placeholder_name", ex.Message);
        Assert.Single(await _repository.GetByTenantAsync(_tenant, CancellationToken.None));
    }

    // The comparison must be resilient to the exact whitespace/case a repeated form submission carries —
    // a host retrying after what looked like a failed submit types the same name, not byte-identical input.
    [Fact]
    public async Task HandleAsync_RefusesADuplicateName_IgnoringCaseAndSurroundingWhitespace()
    {
        await _repository.AddAsync(StudioInstructor.Create(_tenant, "Дар'я"), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new CreateStudioInstructorHandler(_repository)
                .HandleAsync(new CreateStudioInstructorCommand(_tenant, "  ДАР'Я  "), CancellationToken.None));

        Assert.Equal("scheduling.instructor_duplicate_placeholder_name", ex.Message);
    }

    // A LINKED row is a claimed, real, distinct person (DEC-032) — refusing a second unlinked placeholder
    // that happens to share a first name with someone already linked would have no recovery path (the
    // aggregate exposes no rename, #3336) for what might genuinely be two different people. Only the
    // unlinked-vs-unlinked collision this issue reports is unambiguous enough to refuse outright.
    [Fact]
    public async Task HandleAsync_AllowsTheSameName_WhenTheExistingRowIsAlreadyLinked()
    {
        var linked = StudioInstructor.Create(_tenant, "Дар'я");
        linked.LinkActor(new PlatformActorId(Guid.NewGuid()));
        await _repository.AddAsync(linked, CancellationToken.None);

        var dto = await new CreateStudioInstructorHandler(_repository)
            .HandleAsync(new CreateStudioInstructorCommand(_tenant, "Дар'я"), CancellationToken.None);

        Assert.Equal("Дар'я", dto.DisplayName);
        Assert.Equal(2, (await _repository.GetByTenantAsync(_tenant, CancellationToken.None)).Count);
    }

    // Tenant-scoped, matching every other invariant on this aggregate — two studios can each have their
    // own "Дар'я" placeholder without colliding.
    [Fact]
    public async Task HandleAsync_AllowsTheSameName_InADifferentTenant()
    {
        await _repository.AddAsync(StudioInstructor.Create(TenantId.New(), "Дар'я"), CancellationToken.None);

        var dto = await new CreateStudioInstructorHandler(_repository)
            .HandleAsync(new CreateStudioInstructorCommand(_tenant, "Дар'я"), CancellationToken.None);

        Assert.Equal("Дар'я", dto.DisplayName);
    }

    [Fact]
    public async Task HandleAsync_CreatesTheInstructor_WhenNoNameCollisionExists()
    {
        var dto = await new CreateStudioInstructorHandler(_repository)
            .HandleAsync(new CreateStudioInstructorCommand(_tenant, "Олена"), CancellationToken.None);

        Assert.Equal("Олена", dto.DisplayName);
        Assert.Single(await _repository.GetByTenantAsync(_tenant, CancellationToken.None));
    }
}
