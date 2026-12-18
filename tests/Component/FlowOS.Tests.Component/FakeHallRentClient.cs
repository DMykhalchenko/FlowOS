// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Leasing;

namespace FlowOS.Tests.Component;

// #13162 — the hall edit sheet's rent block reads this; the default is a Pro studio whose hall is not for rent. A test of the block sets `State` and reads `Saves`.
public sealed class FakeHallRentClient : IHallRentClient
{
    public HallRentState State { get; set; } = new(
        false, 0, 0, RentalTerms.DefaultEveningFrom, RentalTerms.DefaultEveningToMinutes, true, OperatingMode.Both, null, []);

    public List<(Guid HallId, bool Rentable, long Hour, long Evening)> Saves { get; } = [];

    public Task<HallRentState> GetAsync(TenantId landlordTenantId, Guid hallId, CancellationToken cancellationToken) => Task.FromResult(State);

    public Task SaveAsync(TenantId landlordTenantId, Guid hallId, bool rentable, long hourKopecks, long eveningKopecks, CancellationToken cancellationToken)
    {
        Saves.Add((hallId, rentable, hourKopecks, eveningKopecks));
        return Task.CompletedTask;
    }
}
