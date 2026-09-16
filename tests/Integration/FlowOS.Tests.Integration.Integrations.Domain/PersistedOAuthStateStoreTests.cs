// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Domain.OAuth;
using FlowOS.Modules.Integrations.Infrastructure.OAuth;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Integrations.Domain;

// #3173 — the durable IOAuthStateStore that replaced InMemoryOAuthStateStore. Same EF-InMemory-per-test
// convention as TenantIntegrationTenantIsolationTests (no container needed for CRUD against one context).
public sealed class PersistedOAuthStateStoreTests
{
    private static IntegrationsDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<IntegrationsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new IntegrationsDbContext(options);
    }

    [Fact]
    public async Task StoreThenConsume_ReturnsTheSameState()
    {
        using var db = CreateDb();
        var store = new PersistedOAuthStateStore(db);
        var state = OAuthState.Generate(TimeSpan.FromMinutes(10));

        await store.StoreAsync(state, CancellationToken.None);
        var consumed = await store.ConsumeAsync(state.Value, CancellationToken.None);

        Assert.NotNull(consumed);
        Assert.Equal(state.Value, consumed!.Value);
        Assert.Equal(state.ExpiresAt, consumed.ExpiresAt);
    }

    [Fact]
    public async Task Consume_UnknownValue_ReturnsNull()
    {
        using var db = CreateDb();
        var store = new PersistedOAuthStateStore(db);

        var consumed = await store.ConsumeAsync("never-stored", CancellationToken.None);

        Assert.Null(consumed);
    }

    // Same TryRemove semantics InMemoryOAuthStateStore had: consumed once, whatever the outcome — a
    // callback URL replayed with the same state must not be usable twice.
    [Fact]
    public async Task Consume_IsOneShot_SecondConsumeReturnsNull()
    {
        using var db = CreateDb();
        var store = new PersistedOAuthStateStore(db);
        var state = OAuthState.Generate(TimeSpan.FromMinutes(10));
        await store.StoreAsync(state, CancellationToken.None);

        await store.ConsumeAsync(state.Value, CancellationToken.None);
        var secondAttempt = await store.ConsumeAsync(state.Value, CancellationToken.None);

        Assert.Null(secondAttempt);
    }

    // A fresh circuit hitting the callback (a second replica, or the same one after a restart) reads
    // through the SAME durable store a different DbContext instance wrote to — the whole point of #3173
    // over the in-memory predecessor, which could not survive this.
    [Fact]
    public async Task StoredByOneContext_IsConsumableByAnother()
    {
        var dbName = Guid.NewGuid().ToString();
        var options = new DbContextOptionsBuilder<IntegrationsDbContext>().UseInMemoryDatabase(dbName).Options;
        var state = OAuthState.Generate(TimeSpan.FromMinutes(10));

        using (var writerDb = new IntegrationsDbContext(options))
        {
            await new PersistedOAuthStateStore(writerDb).StoreAsync(state, CancellationToken.None);
        }

        using var readerDb = new IntegrationsDbContext(options);
        var consumed = await new PersistedOAuthStateStore(readerDb).ConsumeAsync(state.Value, CancellationToken.None);

        Assert.NotNull(consumed);
    }
}
