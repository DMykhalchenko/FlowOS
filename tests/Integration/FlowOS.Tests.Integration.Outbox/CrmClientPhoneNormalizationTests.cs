// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Tenancy;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Web.CRM;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #5795 — the claim under test: an existing crm.clients.phone row stored without a leading '+' (bare
// country-code digits, or local Ukrainian form) is canonicalized to AccountPhoneKey's E.164 form, the
// same conservative shape LegacyPhoneNumberNormalization (#5405) already proved for
// AspNetUsers.PhoneNumber. Client.NormalizePhone (Contact.PhoneNumber) cannot add a missing country
// code, so a row like this survives every ordinary write path unchanged — this job, not the aggregate's
// own normalization, is what reaches it.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class CrmClientPhoneNormalizationTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public CrmClientPhoneNormalizationTests(OutboxFixture db) => _db = db;

    private CrmDbContext Crm() => new(new DbContextOptionsBuilder<CrmDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private async Task RunJobAsync()
    {
        await using var crm = Crm();
        await CrmClientPhoneNormalization.RunAsync(crm, new ScopedTenantContextAccessor(), NullLogger.Instance);
    }

    private async Task<string?> StoredPhoneAsync(Guid clientId)
    {
        await using var crm = Crm();
        var client = await crm.Clients.SingleAsync(c => c.Id == new ClientId(clientId));
        return client.Phone;
    }

    // Simulates a row written before phone canonicalization existed — Client.Create/UpdateProfile
    // cannot themselves produce a non-canonical shape today (NormalizePhone preserves a leading '+' it
    // never adds), so the legacy row is reached by editing the column directly, same as
    // LegacyPhoneNumberNormalizationTests reaches its legacy AspNetUsers rows.
    private async Task<Client> CreateClientStoringAsync(string storedPhone)
    {
        var tenant = new TenantId(Guid.NewGuid());
        var client = Client.Create(
            tenant, "Ніна", $"Д{Guid.NewGuid():N}", $"{Guid.NewGuid():N}@example.com", "+380501234567", gdprConsentGiven: true);

        await using var crm = Crm();
        crm.Clients.Add(client);
        await crm.SaveChangesAsync();
        await crm.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE crm.clients SET phone = {storedPhone} WHERE id = {client.Id.Value}");

        return client;
    }

    [Fact]
    public async Task BareCountryCodeDigits_AreCanonicalizedToE164()
    {
        var client = await CreateClientStoringAsync("380639559640");

        await RunJobAsync();

        Assert.Equal("+380639559640", await StoredPhoneAsync(client.Id.Value));
    }

    [Fact]
    public async Task LocalFormatNumber_IsCanonicalizedToE164()
    {
        var client = await CreateClientStoringAsync("0633401101");

        await RunJobAsync();

        Assert.Equal("+380633401101", await StoredPhoneAsync(client.Id.Value));
    }

    [Fact]
    public async Task AnAlreadyCanonicalNumber_IsLeftExactlyAsItIs()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var client = Client.Create(
            tenant, "Ніна", $"Д{Guid.NewGuid():N}", $"{Guid.NewGuid():N}@example.com", "+380501234567", gdprConsentGiven: true);

        await using (var crm = Crm())
        {
            crm.Clients.Add(client);
            await crm.SaveChangesAsync();
        }

        await RunJobAsync();
        await RunJobAsync();

        Assert.Equal("+380501234567", await StoredPhoneAsync(client.Id.Value));
    }

    // Neither an explicit '+' international number nor a shape TryCompleteUkrainianMobile recognizes —
    // refused outright rather than guessed at, same conservative rule as #5405.
    [Fact]
    public async Task AnUnparseableNumber_IsLeftForAPersonToResolve()
    {
        var client = await CreateClientStoringAsync("12345");

        await RunJobAsync();

        Assert.Equal("12345", await StoredPhoneAsync(client.Id.Value));
    }

    // Erase() clears Phone through the domain, but a stray value is written directly here to prove the
    // job's own !IsErased filter — not just "Phone happens to be null" — is what keeps an erased
    // client's row untouched.
    [Fact]
    public async Task ErasedClientWithAStrayPhoneValue_IsNeverTouched()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var client = Client.Create(
            tenant, "Ніна", $"Д{Guid.NewGuid():N}", $"{Guid.NewGuid():N}@example.com", "+380501234567", gdprConsentGiven: true);
        client.Erase(DateTimeOffset.UtcNow);

        await using (var crm = Crm())
        {
            crm.Clients.Add(client);
            await crm.SaveChangesAsync();
            await crm.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE crm.clients SET phone = '0633401101' WHERE id = {client.Id.Value}");
        }

        await RunJobAsync();

        Assert.Equal("0633401101", await StoredPhoneAsync(client.Id.Value));
    }
}
