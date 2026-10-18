// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Leasing;

namespace FlowOS.Tests.Component;

/// <summary>#7360 — the halls of the space, as the test sets them. The default in every test is a space with no halls, so a page that does not care meets no «Зали» switch.</summary>
internal sealed class FakeSpaceHallsClient(SpaceHallsOverview? overview = null) : ISpaceHallsClient
{
    public int Loads { get; private set; }

    public Exception? Failure { get; set; }

    public Task<bool> HasHallsAsync(TenantId tenant, CancellationToken cancellationToken)
        => Failure is null ? Task.FromResult(overview is { Halls.Count: > 0 }) : Task.FromException<bool>(Failure);

    public Task<SpaceHallsOverview> GetAsync(TenantId tenant, CancellationToken cancellationToken)
    {
        Loads++;
        return Failure is null ? Task.FromResult(overview ?? new SpaceHallsOverview([], [])) : Task.FromException<SpaceHallsOverview>(Failure);
    }
}
