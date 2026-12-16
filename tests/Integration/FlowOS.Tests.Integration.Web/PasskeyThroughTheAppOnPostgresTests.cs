// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #11153 — the app's own wiring stores a passkey and finds it again. It runs on PostgreSQL because the passkey is a JSON document, which the in-memory
// provider of .NET 11 cannot materialise at all.
[Trait("Category", "RequiresContainer")]
[Collection(ScenarioCollection.Name)]
public sealed class PasskeyThroughTheAppOnPostgresTests(ScenarioWorld world)
{
    /// The credential store is REACHED — not merely compiled against. Every assertion below fails, with
    /// no exception anywhere, on a context whose model carries no passkey entity.
    [Fact]
    public async Task APasskey_IsStoredAgainstItsAccountAndFoundAgain()
    {
        await using var app = new PasskeyWebFactory(world.ConnectionString);
        using var scope = app.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create($"+38050{System.Security.Cryptography.RandomNumberGenerator.GetInt32(1_000_000, 9_999_999)}"));
        var created = await users.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));

        var credentialId = Guid.NewGuid().ToByteArray();
        var stored = await users.AddOrUpdatePasskeyAsync(user, NewPasskey(credentialId));
        Assert.True(stored.Succeeded, string.Join("; ", stored.Errors.Select(e => e.Description)));

        // The lookup the DOOR makes: a credential id alone, with no account named, resolves the account.
        // This is what lets the sign-in ask for nothing but a gesture.
        var resolved = await users.FindByPasskeyIdAsync(credentialId);
        Assert.NotNull(resolved);
        Assert.Equal(user.Id, resolved.Id);

        // The control, so a passing test above cannot be a store that says yes to everything.
        Assert.Null(await users.FindByPasskeyIdAsync(Guid.NewGuid().ToByteArray()));

        // Removal is allowed down to zero on purpose: a passkey is a RESERVE authenticator, and the
        // account keeps its number and DEC-120 recovery. Refusing the last one would make a lost device
        // unrevokable — the failure this feature owes protection from, not one it may cause.
        var removed = await users.RemovePasskeyAsync(user, credentialId);
        Assert.True(removed.Succeeded);
        Assert.Null(await users.FindByPasskeyIdAsync(credentialId));
    }

    private static UserPasskeyInfo NewPasskey(byte[] credentialId) =>
        new(
            credentialId,
            publicKey: [0x01],
            createdAt: DateTimeOffset.UnixEpoch,
            signCount: 0,
            transports: ["internal"],
            isUserVerified: true,
            isBackupEligible: false,
            isBackedUp: false,
            attestationObject: [0x02],
            clientDataJson: [0x03])
        {
            Name = "iPhone"
        };

    private sealed class PasskeyWebFactory(string connectionString) : FlowOSWebFactory(connectionString)
    {
        protected override void ConfigureContexts(IServiceCollection services) => Repoint<PlatformDbContext>(services);
    }
}
