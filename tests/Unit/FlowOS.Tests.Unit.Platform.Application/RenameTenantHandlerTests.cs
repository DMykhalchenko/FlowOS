// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #8020 — the edit surface renames an existing studio. Name only; the premises wizard names the space at
// Tenant.Create, so this handler is not on the wizard's create path.
public sealed class RenameTenantHandlerTests
{
    private static Task RenameAsync(FakeTenantRepository repo, TenantId id, string name) =>
        new RenameTenantHandler(repo).HandleAsync(new RenameTenantCommand(id, name), CancellationToken.None);

    [Fact]
    public async Task Rename_ChangesTargetTenant_LeavesAnotherUntouched()
    {
        var target = Tenant.Create(TenantId.New(), "Studio A", "studio-a");
        var other = Tenant.Create(TenantId.New(), "Studio B", "studio-b");
        var repo = new FakeTenantRepository();
        repo.Add(target);
        repo.Add(other);

        await RenameAsync(repo, target.Id, "Нова назва");

        Assert.Equal("Нова назва", target.Name);
        Assert.Equal("Studio B", other.Name);
    }

    [Fact]
    public async Task Rename_UnknownTenant_Throws()
    {
        var repo = new FakeTenantRepository();
        repo.Add(Tenant.Create(TenantId.New(), "Studio A", "studio-a"));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => RenameAsync(repo, TenantId.New(), "Нова назва"));

        Assert.Equal("tenant.not_found", ex.Message);
    }
}
