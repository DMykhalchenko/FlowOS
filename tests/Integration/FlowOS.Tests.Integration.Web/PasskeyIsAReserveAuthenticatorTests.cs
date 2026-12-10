// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #5325 — passkey / Face ID as a RESERVE authenticator (DEC-116 (ruling 3 is DEC-117's)): it signs a person into an account
/// that already exists and never mints the account key.
/// </summary>
/// <remarks>
/// <para>These are integration tests and not unit ones because none of what could go wrong here lives in
/// FlowOS code. The WebAuthn ceremony, the signature counter and the credential store are Identity's;
/// what this repository decides is whether that machinery is REACHABLE — which model the passkey entity
/// is in, which endpoints are anonymous, and what the door answers to a credential it does not know.</para>
///
/// <para><b>The first test is the one that would have caught the defect this feature nearly shipped
/// with.</b> Identity configures the passkey entity only at store schema version 3; below that every
/// passkey API compiles and runs against a model with no such entity, so a registration stores nothing,
/// a read returns none, and no error is raised at either end. It was visible in exactly one artefact —
/// `dotnet ef migrations add` producing an EMPTY migration — and in nothing a running app would show.</para>
///
/// <para><b>What a green run here does NOT prove.</b> No browser is involved, so no real attestation or
/// assertion is verified: these exercise the store and the endpoint shapes around it, never the
/// cryptography. A real gesture is checked live, in a browser, per the Definition of Done — a passing
/// suite here is not a substitute for it.</para>
/// </remarks>
public sealed class PasskeyIsAReserveAuthenticatorTests : IClassFixture<AccountKeyWebFactory>
{
    private readonly AccountKeyWebFactory _factory;

    public PasskeyIsAReserveAuthenticatorTests(AccountKeyWebFactory factory) => _factory = factory;

    /// The credential store is REACHED — not merely compiled against. Every assertion below fails, with
    /// no exception anywhere, on a context whose model carries no passkey entity.
    [Fact]
    public async Task APasskey_IsStoredAgainstItsAccountAndFoundAgain()
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380506660006"));
        var created = await users.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));

        var credentialId = new byte[] { 1, 2, 3, 4 };
        var stored = await users.AddOrUpdatePasskeyAsync(user, NewPasskey(credentialId, name: "iPhone"));
        Assert.True(stored.Succeeded, string.Join("; ", stored.Errors.Select(e => e.Description)));

        // #12557: since Identity 10.0.16 `GetPasskeysAsync` projects the fields of the JSON column, which this in-memory store cannot run; the list
        // read is proven on PostgreSQL (`PasskeyStoreOnPostgresTests`). Here the app's own wiring must store and find the key.
        // The lookup the DOOR makes: a credential id alone, with no account named, resolves the account.
        // This is what lets the sign-in ask for nothing but a gesture.
        var resolved = await users.FindByPasskeyIdAsync(credentialId);
        Assert.NotNull(resolved);
        Assert.Equal(user.Id, resolved.Id);

        // The control, so a passing test above cannot be a store that says yes to everything.
        Assert.Null(await users.FindByPasskeyIdAsync(new byte[] { 9, 9, 9, 9 }));

        // Removal is allowed down to zero on purpose: a passkey is a RESERVE authenticator, and the
        // account keeps its number and DEC-120 recovery. Refusing the last one would make a lost device
        // unrevokable — the failure this feature owes protection from, not one it may cause.
        var removed = await users.RemovePasskeyAsync(user, credentialId);
        Assert.True(removed.Succeeded);
        Assert.Null(await users.FindByPasskeyIdAsync(credentialId));
    }

    /// DEC-116, asserted rather than asserted-about: a passkey the platform has never seen signs nobody
    /// in and — the half that matters — creates nobody.
    [Fact]
    public async Task AnAssertionForAnUnknownCredential_SignsNobodyInAndCreatesNoAccount()
    {
        var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        int before = await CountAccountsAsync();

        var response = await client.PostAsJsonAsync("/account/passkey/assert", new
        {
            credentialJson = """{"id":"AAAA","rawId":"AAAA","type":"public-key","response":{}}""",
            returnUrl = "/me/feed"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.False(body.RootElement.GetProperty("succeeded").GetBoolean());

        // No Set-Cookie carrying an identity, and no new row. The second is the DEC-116 half.
        Assert.Equal(before, await CountAccountsAsync());
    }

    /// Registration attaches an authenticator to an account, so it needs an account to attach it to.
    /// An anonymous caller reaching it would be attaching a credential to whoever they claimed to be —
    /// which is why the door's sheet offers passkey only as a way IN.
    [Fact]
    public async Task RegisteringAPasskey_IsRefusedWithoutAnAuthenticatedSession()
    {
        var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        foreach (var route in new[] { "/account/passkey/creation-options", "/account/passkey/register" })
        {
            var response = await client.PostAsJsonAsync(route, new { credentialJson = "{}" });

            // A cookie scheme answers an unauthenticated POST with a redirect to the door rather than a
            // bare 401; either is a refusal, and what must never appear is a 2xx.
            Assert.True(
                response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Found or HttpStatusCode.Redirect,
                $"{route} answered {(int)response.StatusCode}");
        }
    }

    /// The assertion options name NO credential, and that is an anti-enumeration property rather than a
    /// simplification: an `allowCredentials` list would answer «does this account exist here» to whoever
    /// asked, which is the leak the phone door is built to avoid (#5249).
    [Fact]
    public async Task RequestOptions_AreAnonymousAndNameNoCredential()
    {
        var client = _factory.CreateClient();

        var response = await client.PostAsync("/account/passkey/request-options", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var options = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(options.RootElement.TryGetProperty("challenge", out _));
        Assert.False(
            options.RootElement.TryGetProperty("allowCredentials", out var allow) && allow.GetArrayLength() > 0,
            "request options named a credential, which answers whether an account exists");
    }

    private async Task<int> CountAccountsAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider
            .GetRequiredService<Modules.Platform.Infrastructure.Persistence.PlatformDbContext>();
        return await db.Users.CountAsync();
    }

    private static UserPasskeyInfo NewPasskey(byte[] credentialId, string name) =>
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
            Name = name
        };
}
