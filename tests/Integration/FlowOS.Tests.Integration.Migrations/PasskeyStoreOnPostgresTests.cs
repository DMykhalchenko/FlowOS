// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #12557 — Identity 10.0.16 reads a person's passkeys by projecting the fields of the JSON column `Data` (it no longer returns the attestation and
// client data). The in-memory provider cannot run that projection, so the store is proven where it runs in production: a real PostgreSQL, through
// the same `UserManager` the security settings, the account page, sign-in ways and erasure call.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class PasskeyStoreOnPostgresTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private ServiceProvider _services = null!;

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_passkey_store_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        var connectionString = postgres.GetConnectionString(databaseName);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<PlatformDbContext>(o => o.UseNpgsql(connectionString));
        services.AddIdentityCore<FlowOSUser>(o =>
            {
                o.User.RequireUniqueEmail = false;
                o.Stores.SchemaVersion = IdentitySchemaVersions.Version3;
            })
            .AddRoles<FlowOSRole>()
            .AddEntityFrameworkStores<PlatformDbContext>();
        _services = services.BuildServiceProvider();

        await using var scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<PlatformDbContext>().Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync() => await _services.DisposeAsync();

    [Fact]
    public async Task APasskey_IsStoredListedFoundAndRemoved()
    {
        await using var scope = _services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380506660016"));
        Assert.True((await users.CreateAsync(user)).Succeeded);

        byte[] credentialId = [1, 2, 3, 4];
        Assert.True((await users.AddOrUpdatePasskeyAsync(user, NewPasskey(credentialId, "iPhone"))).Succeeded);

        // #11153: Identity 11 adds Aaguid to the document. A row written before it has no such key, and must stay readable after the upgrade.
        await scope.ServiceProvider.GetRequiredService<PlatformDbContext>().Database
            .ExecuteSqlAsync($"""UPDATE public."AspNetUserPasskeys" SET "Data" = "Data" - 'Aaguid'""");

        var listed = Assert.Single(await users.GetPasskeysAsync(user));
        Assert.Equal("iPhone", listed.Name);
        Assert.Equal(credentialId, listed.CredentialId);
        Assert.Equal(7u, listed.SignCount);

        Assert.Equal(user.Id, (await users.FindByPasskeyIdAsync(credentialId))?.Id);
        Assert.Null(await users.FindByPasskeyIdAsync([9, 9, 9, 9]));

        Assert.True((await users.RemovePasskeyAsync(user, credentialId)).Succeeded);
        Assert.Empty(await users.GetPasskeysAsync(user));
    }

    private static UserPasskeyInfo NewPasskey(byte[] credentialId, string name) =>
        new(
            credentialId,
            publicKey: [0x01],
            createdAt: DateTimeOffset.UnixEpoch,
            signCount: 7,
            transports: ["internal"],
            isUserVerified: true,
            isBackupEligible: false,
            isBackedUp: false,
            attestationObject: [0x02],
            clientDataJson: [0x03])
        {
            Name = name
        };
}
