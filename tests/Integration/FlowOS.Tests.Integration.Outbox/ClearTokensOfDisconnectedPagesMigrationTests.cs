// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;
using FlowOS.Modules.Messenger.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #13761 — connections ended before the change lose what Meta gave; a live or degraded one must keep it, or a space stops working.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class ClearTokensOfDisconnectedPagesMigrationTests : IAsyncLifetime
{
    private const string Before = "20261112214046_AddPractitionerInstagramConnections";
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);
    private static readonly MetaPageId PlatformPage = new("platform-page");

    private readonly SharedPostgresContainer _postgres = new();
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        var database = $"messenger_clear_tokens_{Guid.NewGuid():N}";
        await _postgres.EnsureDatabaseAsync(database);
        _connectionString = _postgres.GetConnectionString(database);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private MessengerDbContext Db() =>
        new(new DbContextOptionsBuilder<MessengerDbContext>().UseNpgsql(_connectionString).Options);

    private static MessengerPageConnection Page(string id) =>
        MessengerPageConnection.Connect(TenantId.New(), new MetaPageId(id), MessengerSurface.Facebook, "token-" + id, Now);

    private static PlatformMessengerBinding Binding(string psid)
    {
        var binding = PlatformMessengerBinding.Issue(
            PlatformActorId.New(), MessengerSurface.Facebook, PlatformPage, PlatformMessengerBinding.NewCode(), Now);
        binding.Activate(PlatformPage, psid, "Olena K", "uk", Now);
        return binding;
    }

    [Fact]
    public async Task OnlyEndedConnections_AreCleared()
    {
        var degraded = Page("degraded");
        degraded.MarkDegraded("token_expired", Now);

        await using (var db = Db())
        {
            await db.GetService<IMigrator>().MigrateAsync(Before);
            db.AddRange(
                Page("live"), degraded, Page("ended"), Binding("psid-live"), Binding("psid-ended"),
                PractitionerInstagramConnection.Connect(PlatformActorId.New(), "ig-live", "live.yoga", "BUSINESS", Now),
                PractitionerInstagramConnection.Connect(PlatformActorId.New(), "ig-ended", "ended.yoga", "BUSINESS", Now));
            await db.SaveChangesAsync();

            // The rows as the old code left them: ended by status alone.
            await db.MessengerPageConnections.Where(p => p.PageId == new MetaPageId("ended"))
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, MessengerPageConnectionStatus.Disconnected));
            await db.PlatformMessengerBindings.Where(b => b.PageScopedUserId == "psid-ended")
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.Status, PlatformMessengerBindingStatus.Revoked));
            await db.PractitionerInstagramConnections.Where(c => c.InstagramUserId == "ig-ended")
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, PractitionerInstagramConnectionStatus.Disconnected));
        }

        await using (var db = Db())
            await db.Database.MigrateAsync();

        await using var read = Db();
        var tokens = await read.MessengerPageConnections.ToDictionaryAsync(p => p.PageId.Value, p => p.PageAccessToken);
        Assert.Equal("token-live", tokens["live"]);
        Assert.Equal("token-degraded", tokens["degraded"]);
        Assert.Empty(tokens["ended"]);

        var bindings = await read.PlatformMessengerBindings.ToListAsync();
        Assert.Equal("psid-live", bindings.Single(b => b.Status == PlatformMessengerBindingStatus.Active).PageScopedUserId);
        var revoked = bindings.Single(b => b.Status == PlatformMessengerBindingStatus.Revoked);
        Assert.Null(revoked.PageScopedUserId);
        Assert.Null(revoked.DisplayName);

        var instagram = await read.PractitionerInstagramConnections.ToListAsync();
        Assert.Equal("live.yoga", instagram.Single(c => c.IsConnected).Username);
        var ended = instagram.Single(c => !c.IsConnected);
        Assert.Empty(ended.InstagramUserId);
        Assert.Empty(ended.Username);
    }
}
