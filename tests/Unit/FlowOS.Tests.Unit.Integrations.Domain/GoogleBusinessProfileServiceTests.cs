// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Commands;
using FlowOS.Modules.Integrations.Application.GoogleBusinessProfile;
using FlowOS.Modules.Integrations.Application.OAuth;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Application.Security;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.Errors;
using FlowOS.Modules.Integrations.Infrastructure.Logging;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Domain;

// #10258 (G4) — reading the connected Business Profile and pointing its booking link, with one silent refresh on a 401.
public sealed class GoogleBusinessProfileServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly GoogleBusinessLocation Location = new("locations/123", "Простір Дихання", "вул. Петра Сагайдачного, 12", "Київ", "+380 67 123 45 67");

    [Fact]
    public async Task GetProfileAsync_ReturnsTheFirstLocation_WithTheStoredTokenDecrypted()
    {
        var fixture = Fixture.Connected();

        var profile = await fixture.Service.GetProfileAsync(Tenant, CancellationToken.None);

        Assert.Equal(Location, profile);
        Assert.Equal(["access-1"], fixture.Client.TokensSeen);
    }

    [Fact]
    public async Task GetProfileAsync_OnAnExpiredToken_RefreshesOnceAndRetriesWithTheFreshToken()
    {
        var fixture = Fixture.Connected();
        fixture.Client.UnauthorizedFor.Add("access-1");

        var profile = await fixture.Service.GetProfileAsync(Tenant, CancellationToken.None);

        Assert.Equal(Location, profile);
        Assert.Equal(["access-1", "access-2"], fixture.Client.TokensSeen);
        Assert.Equal(1, fixture.OAuth.Refreshes);
    }

    [Fact]
    public async Task GetProfileAsync_WhenTheFreshTokenIsRefusedToo_PropagatesInsteadOfLooping()
    {
        var fixture = Fixture.Connected();
        fixture.Client.UnauthorizedFor.Add("access-1");
        fixture.Client.UnauthorizedFor.Add("access-2");

        await Assert.ThrowsAsync<GoogleBusinessApiException>(() => fixture.Service.GetProfileAsync(Tenant, CancellationToken.None));

        Assert.Equal(1, fixture.OAuth.Refreshes);
    }

    [Fact]
    public async Task GetProfileAsync_WithNoConnectedProfile_IsAccountNotConnected()
    {
        var fixture = Fixture.NotConnected();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Service.GetProfileAsync(Tenant, CancellationToken.None));

        Assert.Equal(IntegrationErrors.AccountNotConnected, ex.Message);
    }

    [Fact]
    public async Task SetBookingLinkAsync_PointsTheFirstLocationAtTheSpacePage()
    {
        var fixture = Fixture.Connected();
        var link = new Uri("https://flowos.in.ua/s/prostir-dykhannia");

        var done = await fixture.Service.SetBookingLinkAsync(Tenant, link, CancellationToken.None);

        Assert.True(done);
        Assert.Equal([("locations/123", link)], fixture.Client.BookingLinks);
    }

    [Fact]
    public async Task SetBookingLinkAsync_WhenTheAccountManagesNoProfile_DoesNothingAndSaysSo()
    {
        var fixture = Fixture.Connected();
        fixture.Client.Location = null;

        var done = await fixture.Service.SetBookingLinkAsync(Tenant, new Uri("https://flowos.in.ua/s/x"), CancellationToken.None);

        Assert.False(done);
        Assert.Empty(fixture.Client.BookingLinks);
    }

    private sealed class Fixture
    {
        public required FakeClient Client { get; init; }

        public required FakeOAuth OAuth { get; init; }

        public required GoogleBusinessProfileService Service { get; init; }

        public static Fixture NotConnected() => Build(connect: false);

        public static Fixture Connected() => Build(connect: true);

        private static Fixture Build(bool connect)
        {
            var accounts = new Accounts();
            if (connect)
            {
                accounts.Items.Add(ExternalAccount.Connect(
                    Tenant, ExternalProvider.Google, ExternalCapability.BusinessProfile, "g-1",
                    "enc:access-1", "enc:refresh-1", Now.AddHours(1), Guid.NewGuid(), Now));
            }

            var client = new FakeClient();
            var oauth = new FakeOAuth();
            var encryption = new Encryption();
            var refresh = new RefreshExternalTokenHandler(accounts, new InMemoryIntegrationEventLogger(), encryption);
            return new Fixture
            {
                Client = client,
                OAuth = oauth,
                Service = new GoogleBusinessProfileService(accounts, client, oauth, encryption, refresh, new FixedTime(Now)),
            };
        }
    }

    private sealed class FakeClient : IGoogleBusinessProfileClient
    {
        public GoogleBusinessLocation? Location { get; set; } = GoogleBusinessProfileServiceTests.Location;

        public List<string> TokensSeen { get; } = [];

        public HashSet<string> UnauthorizedFor { get; } = [];

        public List<(string Location, Uri Link)> BookingLinks { get; } = [];

        public Task<GoogleBusinessLocation?> GetFirstLocationAsync(string accessToken, CancellationToken cancellationToken)
        {
            TokensSeen.Add(accessToken);
            if (UnauthorizedFor.Contains(accessToken))
                throw new GoogleBusinessApiException(401, "expired");

            return Task.FromResult(Location);
        }

        public Task SetBookingLinkAsync(string accessToken, string locationName, Uri uri, CancellationToken cancellationToken)
        {
            BookingLinks.Add((locationName, uri));
            return Task.CompletedTask;
        }
    }

    private sealed class FakeOAuth : IGoogleOAuthClient
    {
        public int Refreshes { get; private set; }

        public Task<GoogleOAuthTokenResult> ExchangeCodeAsync(string code, string redirectUri, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<GoogleOAuthTokenResult> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
        {
            Refreshes++;
            return Task.FromResult(new GoogleOAuthTokenResult("access-2", null, 3600, null));
        }
    }

    private sealed class Encryption : ICredentialEncryptionService
    {
        public string Encrypt(string plaintext, TenantId tenantId) => $"enc:{plaintext}";

        public string Decrypt(string ciphertext, TenantId tenantId) => ciphertext.Replace("enc:", "");
    }

    private sealed class Accounts : IExternalAccountRepository
    {
        public List<ExternalAccount> Items { get; } = [];

        public Task<ExternalAccount?> FindConnectedAsync(TenantId t, ExternalProvider p, ExternalCapability c, CancellationToken ct)
            => Task.FromResult(Items.FirstOrDefault(a => a.TenantId == t && a.Provider == p && a.Capability == c && a.IsConnected));

        public Task<ExternalAccount?> FindAsync(TenantId t, ExternalProvider p, ExternalCapability c, CancellationToken ct)
            => Task.FromResult(Items.FirstOrDefault(a => a.TenantId == t && a.Provider == p && a.Capability == c));

        public Task AddAsync(ExternalAccount account, CancellationToken ct)
        {
            Items.Add(account);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
