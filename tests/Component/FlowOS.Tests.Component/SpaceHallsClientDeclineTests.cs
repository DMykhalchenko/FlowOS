// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using FlowOS.Web.Leasing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #13163 (D18-H2 «Відхилити») — the studio refuses a pending request through the Web client: the real client over the real handler and repository (in memory).
public sealed class SpaceHallsClientDeclineTests : IDisposable
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Start = new(2099, 10, 14, 15, 0, 0, TimeSpan.Zero);

    private readonly ServiceProvider _services;
    private readonly string _database = Guid.NewGuid().ToString();

    public SpaceHallsClientDeclineTests()
    {
        _services = new ServiceCollection()
            .AddDbContext<LeasingDbContext>(o => o.UseInMemoryDatabase(_database))
            .AddScoped<IHallRentalRequestRepository, HallRentalRequestRepository>()
            .AddSingleton(TimeProvider.System)
            .AddScoped<DeclineHallRentalHandler>()
            .BuildServiceProvider();
    }

    public void Dispose() => _services.Dispose();

    private SpaceHallsClient Client() => new(_services.GetRequiredService<IServiceScopeFactory>());

    private async Task<HallRentalRequest> PendingAsync(TenantId landlord)
    {
        var request = HallRentalRequest.Request(landlord, new PlatformActorId(Guid.NewGuid()), Guid.NewGuid(), Start, Start.AddMinutes(90), 24, Start.AddDays(-3));
        using var scope = _services.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IHallRentalRequestRepository>();
        await repository.AddAsync(request, CancellationToken.None);
        await repository.SaveChangesAsync(CancellationToken.None);
        return request;
    }

    private async Task<HallRentalRequest> ReloadAsync(HallRentalRequestId id)
    {
        await using var ctx = new LeasingDbContext(new DbContextOptionsBuilder<LeasingDbContext>().UseInMemoryDatabase(_database).Options);
        return await ctx.Set<HallRentalRequest>().AsNoTracking().SingleAsync(r => r.Id == id);
    }

    [Fact]
    public async Task Decline_RefusesThePendingRequest_AndRecordsTheDecision()
    {
        var request = await PendingAsync(Studio);

        await Client().DeclineAsync(Studio, request.Id.Value, CancellationToken.None);

        var saved = await ReloadAsync(request.Id);
        Assert.Equal(HallRentalStatus.Declined, saved.Status);
        Assert.NotNull(saved.DecidedAt);
    }

    [Fact]
    public async Task Decline_ByAnotherStudio_FindsNothing_AndLeavesTheRequestPending()
    {
        var request = await PendingAsync(Studio);

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => Client().DeclineAsync(TenantId.New(), request.Id.Value, CancellationToken.None));

        Assert.Equal("hall_rental.not_found", refusal.Message);
        Assert.Equal(HallRentalStatus.Pending, (await ReloadAsync(request.Id)).Status);
    }

    [Fact]
    public async Task Decline_OfAnAnsweredRequest_TravelsAsItsCode()
    {
        var request = await PendingAsync(Studio);
        await Client().DeclineAsync(Studio, request.Id.Value, CancellationToken.None);

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => Client().DeclineAsync(Studio, request.Id.Value, CancellationToken.None));

        Assert.StartsWith("hall_rental.", refusal.Message);
    }
}
