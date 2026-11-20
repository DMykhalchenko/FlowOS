// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.CRM.Application;

// #7486 / DEC-277 item 5 — the host's merge of two clients through the handler: the survivor keeps what it has and fills what it lacks from the
// retired record, and a client of another space is not found.
public sealed class MergeClientsHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private readonly TimeProvider _clock = new FixedClock(new DateTimeOffset(2026, 11, 20, 9, 0, 0, TimeSpan.Zero));

    private static async Task<(FakeClientRepository Repo, Client Survivor, Client Retired)> SeedAsync(string? survivorPhone, string? retiredPhone)
    {
        var repo = new FakeClientRepository();
        var survivor = Client.Create(Tenant, "Олена", "Коваль", "olena@example.com", survivorPhone, gdprConsentGiven: true);
        var retired = Client.Create(Tenant, "Оля", "Коваль", "olya@example.com", retiredPhone, gdprConsentGiven: true);
        await repo.AddAsync(survivor, CancellationToken.None);
        await repo.AddAsync(retired, CancellationToken.None);
        return (repo, survivor, retired);
    }

    [Fact]
    public async Task TheSurvivorTakesAPhoneItLacks_KeepsItsEmail_AndTheRetiredEmailIsInTheNote()
    {
        var (repo, survivor, retired) = await SeedAsync(null, "+380671234567");

        var dto = await new MergeClientsHandler(repo, _clock)
            .HandleAsync(new MergeClientsCommand(Tenant, survivor.Id, retired.Id), CancellationToken.None);

        Assert.Equal("+380671234567", survivor.Phone);
        Assert.Equal("olena@example.com", survivor.Email);
        Assert.Contains("<olya@example.com>", survivor.PrivateNote);
        Assert.Equal(survivor.Id.Value, dto.Id);
        Assert.Equal(survivor.Id, retired.MergedIntoClientId);
    }

    [Fact]
    public async Task APhoneTheSurvivorAlreadyHas_IsNeverOverwritten()
    {
        var (repo, survivor, retired) = await SeedAsync("+380501111111", "+380672222222");

        await new MergeClientsHandler(repo, _clock)
            .HandleAsync(new MergeClientsCommand(Tenant, survivor.Id, retired.Id), CancellationToken.None);

        Assert.Equal("+380501111111", survivor.Phone);
    }

    [Fact]
    public async Task AClientOfAnotherSpace_IsNotFound_AndNothingChanges()
    {
        var (repo, survivor, retired) = await SeedAsync(null, null);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new MergeClientsHandler(repo, _clock).HandleAsync(
                new MergeClientsCommand(TenantId.New(), survivor.Id, retired.Id), CancellationToken.None));

        Assert.Equal("crm.client_not_found", ex.Message);
        Assert.Null(retired.MergedIntoClientId);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
