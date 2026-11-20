// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using Xunit;

namespace FlowOS.Tests.Unit.CRM.Application;

// #7486, DEC-277 item 5 (D27-S5) — the phone rule of a client the host creates: a phone that already belongs to a client of the space is refused (the host merges instead).
public sealed class ClientPhoneRuleTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private const string Phone = "+380671234567";

    private static Task<FlowOS.Modules.CRM.Application.Queries.ClientDto> CreateAsync(FakeClientRepository repo, TenantId tenant, string first, string? phone) =>
        new CreateClientHandler(repo).HandleAsync(
            new CreateClientCommand(tenant, first, "Koval", $"{first.ToLowerInvariant()}@example.com", phone, GdprConsentGiven: true), CancellationToken.None);

    [Fact]
    public async Task ASecondClientWithTheSamePhone_IsRefused_WithTheTypedKey()
    {
        var repo = new FakeClientRepository();
        await CreateAsync(repo, Tenant, "Ana", Phone);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateAsync(repo, Tenant, "Bohdan", Phone));

        Assert.Equal(DomainErrorCodes.Crm.ClientPhoneDuplicate, ex.Message);
    }

    [Fact]
    public async Task TheSamePhoneInAnotherSpace_IsAnotherPerson()
    {
        var repo = new FakeClientRepository();
        await CreateAsync(repo, Tenant, "Ana", Phone);

        var other = await CreateAsync(repo, TenantId.New(), "Bohdan", Phone);

        Assert.Equal("bohdan@example.com", other.Email);
    }

    [Fact]
    public async Task ClientsWithoutAPhone_CanBeCreatedAnyNumberOfTimes()
    {
        var repo = new FakeClientRepository();

        await CreateAsync(repo, Tenant, "Ana", null);
        await CreateAsync(repo, Tenant, "Bohdan", null);
        await CreateAsync(repo, Tenant, "Cyril", "  ");
    }

    [Fact]
    public async Task AnErasedClientsPhone_IsFreeAgain()
    {
        var repo = new FakeClientRepository();
        var first = await CreateAsync(repo, Tenant, "Ana", Phone);
        var stored = await repo.FindAsync(new FlowOS.Modules.CRM.Domain.ValueObjects.ClientId(first.Id), Tenant, CancellationToken.None);
        stored!.Erase(new DateTimeOffset(2026, 11, 20, 9, 0, 0, TimeSpan.Zero));

        var second = await CreateAsync(repo, Tenant, "Bohdan", Phone);

        Assert.Equal("bohdan@example.com", second.Email);
    }
}
