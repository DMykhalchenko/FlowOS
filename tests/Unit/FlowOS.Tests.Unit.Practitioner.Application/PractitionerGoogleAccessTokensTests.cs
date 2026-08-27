// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Integrations;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

// #4562 — before this, HandlePractitionerOAuthCallbackHandler wrote RefreshToken and ExpiresAtUtc and
// NOTHING ever read either one again: all three read paths deserialized into a minimal
// `(string? AccessToken)` shape, so a credential's expiry was structurally unreadable from every place
// that used it, and no code anywhere exchanged a refresh token for a new access token. A Google access
// token lasts about an hour, so every connection was expected to stop working within an hour of being
// made — and #4525's Degraded wiring then reported that faithfully, which is what made "reconnect" the
// routine practitioner experience instead of an exceptional one.
public sealed class PractitionerGoogleAccessTokensTests
{
    private static readonly PlatformActorId ActorId = new(Guid.NewGuid());

    [Fact]
    public async Task LiveToken_IsReturnedAsIs_WithoutRefreshing()
    {
        var now = DateTimeOffset.UtcNow;
        var (repository, integration) = await SeedAsync(now.AddHours(1), refreshToken: "refresh-token");
        // Succeeding() configures the code EXCHANGE only, so RefreshAsync throws if it is reached — a
        // resolver that refreshed unconditionally would fail here rather than quietly burning the grant.
        var oauth = FakeGoogleOAuthClient.Succeeding();

        var result = await Resolver(repository, oauth).ResolveAsync(integration, now, CancellationToken.None);

        Assert.Equal(GoogleAccessTokenOutcome.Available, result.Outcome);
        Assert.Equal("access-token", result.AccessToken);
        Assert.Empty(oauth.RefreshedWith);
    }

    // The leeway matters because the token is handed to an adapter call that then has to travel: a token
    // with seconds left is a 401 in a slower moment.
    [Fact]
    public async Task TokenInsideTheExpiryLeeway_IsTreatedAsExpired()
    {
        var now = DateTimeOffset.UtcNow;
        var (repository, integration) = await SeedAsync(
            now + PractitionerGoogleAccessTokens.ExpiryLeeway - TimeSpan.FromSeconds(30), refreshToken: "refresh-token");
        var oauth = FakeGoogleOAuthClient.Succeeding().RefreshingTo("fresh-access-token");

        var result = await Resolver(repository, oauth).ResolveAsync(integration, now, CancellationToken.None);

        Assert.Equal(GoogleAccessTokenOutcome.Available, result.Outcome);
        Assert.Equal("fresh-access-token", result.AccessToken);
    }

    [Fact]
    public async Task ExpiredToken_IsRefreshed_WithTheStoredRefreshToken_AndPersisted()
    {
        var now = DateTimeOffset.UtcNow;
        var (repository, integration) = await SeedAsync(now.AddMinutes(-1), refreshToken: "refresh-token");
        var oauth = FakeGoogleOAuthClient.Succeeding().RefreshingTo("fresh-access-token");

        var result = await Resolver(repository, oauth).ResolveAsync(integration, now, CancellationToken.None);

        Assert.Equal(GoogleAccessTokenOutcome.Available, result.Outcome);
        Assert.Equal("fresh-access-token", result.AccessToken);
        // The token PRESENTED to Google, not merely that a refresh happened: presenting the access token
        // by mistake would also "refresh once" and then fail forever.
        Assert.Equal("refresh-token", Assert.Single(oauth.RefreshedWith));
        Assert.True(repository.SaveChangesCalled);
        Assert.Equal("fresh-access-token", StoredPayload(integration).AccessToken);
    }

    // The detail that decides whether this fix survives its second hour. A refresh grant normally answers
    // WITHOUT a refresh token — Google returns one only when it rotates the grant — so writing the
    // response's null back over the stored one discards the only thing that can refresh again. The
    // connection would then die exactly one hour later, indistinguishable from never having refreshed.
    [Fact]
    public async Task Refresh_KeepsTheStoredRefreshToken_WhenGoogleReturnsNone()
    {
        var now = DateTimeOffset.UtcNow;
        var (repository, integration) = await SeedAsync(now.AddMinutes(-1), refreshToken: "refresh-token");
        var oauth = FakeGoogleOAuthClient.Succeeding().RefreshingTo("fresh-access-token", refreshToken: null);

        await Resolver(repository, oauth).ResolveAsync(integration, now, CancellationToken.None);

        Assert.Equal("refresh-token", StoredPayload(integration).RefreshToken);
    }

    [Fact]
    public async Task Refresh_AdoptsARotatedRefreshToken_WhenGoogleSendsOne()
    {
        var now = DateTimeOffset.UtcNow;
        var (repository, integration) = await SeedAsync(now.AddMinutes(-1), refreshToken: "refresh-token");
        var oauth = FakeGoogleOAuthClient.Succeeding().RefreshingTo("fresh-access-token", refreshToken: "rotated-refresh-token");

        await Resolver(repository, oauth).ResolveAsync(integration, now, CancellationToken.None);

        Assert.Equal("rotated-refresh-token", StoredPayload(integration).RefreshToken);
    }

    [Fact]
    public async Task RefreshedCredential_CarriesTheNewExpiry_SoTheNextTickDoesNotRefreshAgain()
    {
        var now = DateTimeOffset.UtcNow;
        var (repository, integration) = await SeedAsync(now.AddMinutes(-1), refreshToken: "refresh-token");
        var oauth = FakeGoogleOAuthClient.Succeeding().RefreshingTo("fresh-access-token", expiresIn: 3600);

        await Resolver(repository, oauth).ResolveAsync(integration, now, CancellationToken.None);

        Assert.Equal(now.AddSeconds(3600), StoredPayload(integration).ExpiresAtUtc);
    }

    [Fact]
    public async Task ExpiredToken_WithNoRefreshToken_ReportsRefreshFailed()
    {
        var now = DateTimeOffset.UtcNow;
        var (repository, integration) = await SeedAsync(now.AddMinutes(-1), refreshToken: null);

        var result = await Resolver(repository, FakeGoogleOAuthClient.Succeeding())
            .ResolveAsync(integration, now, CancellationToken.None);

        Assert.Equal(GoogleAccessTokenOutcome.RefreshFailed, result.Outcome);
        Assert.Null(result.AccessToken);
    }

    [Fact]
    public async Task RefusedRefresh_ReportsRefreshFailed_AndPersistsNothing()
    {
        var now = DateTimeOffset.UtcNow;
        var (repository, integration) = await SeedAsync(now.AddMinutes(-1), refreshToken: "refresh-token");
        var oauth = FakeGoogleOAuthClient.Succeeding().RefreshRejecting();

        var result = await Resolver(repository, oauth).ResolveAsync(integration, now, CancellationToken.None);

        Assert.Equal(GoogleAccessTokenOutcome.RefreshFailed, result.Outcome);
        Assert.False(repository.SaveChangesCalled);
        Assert.Equal("access-token", StoredPayload(integration).AccessToken);
    }

    // An exchange that returned no expires_in leaves the lifetime UNKNOWN, and an unknown spent as
    // "expired" would refresh on every tick for a token that may be perfectly good. Hand the stored one
    // over; if it really is dead, the adapter's own failure degrades the integration (#4525).
    [Fact]
    public async Task UnknownExpiry_IsNotTreatedAsExpired()
    {
        var now = DateTimeOffset.UtcNow;
        var (repository, integration) = await SeedAsync(expiresAt: null, refreshToken: "refresh-token");
        var oauth = FakeGoogleOAuthClient.Succeeding();

        var result = await Resolver(repository, oauth).ResolveAsync(integration, now, CancellationToken.None);

        Assert.Equal(GoogleAccessTokenOutcome.Available, result.Outcome);
        Assert.Empty(oauth.RefreshedWith);
    }

    [Fact]
    public async Task UnreadableCredential_IsUnreadable_NotARefreshFailure()
    {
        var repository = new FakePractitionerIntegrationRepository();
        var integration = PractitionerIntegration.Create(ActorId, PractitionerIntegrationProvider.GoogleCalendar);
        integration.InitiateOAuth();
        integration.MarkConnected(OAuthCredential.From("enc:not-json"));
        await repository.AddAsync(integration, CancellationToken.None);

        var result = await Resolver(repository, FakeGoogleOAuthClient.Succeeding())
            .ResolveAsync(integration, DateTimeOffset.UtcNow, CancellationToken.None);

        // Distinct from RefreshFailed on purpose: the caller degrades on a refusal (the practitioner must
        // reconnect) but only skips on this, because a blob we cannot decrypt is our data fault and
        // degrading on it would blame the practitioner for it.
        Assert.Equal(GoogleAccessTokenOutcome.Unreadable, result.Outcome);
    }

    private static PractitionerGoogleAccessTokens Resolver(
        FakePractitionerIntegrationRepository repository, FakeGoogleOAuthClient oauth)
        => new(new FakePractitionerCredentialEncryptionService(), oauth, repository,
            NullLogger<PractitionerGoogleAccessTokens>.Instance);

    private static async Task<(FakePractitionerIntegrationRepository Repository, PractitionerIntegration Integration)> SeedAsync(
        DateTimeOffset? expiresAt, string? refreshToken)
    {
        var repository = new FakePractitionerIntegrationRepository();
        var integration = PractitionerIntegration.Create(ActorId, PractitionerIntegrationProvider.GoogleCalendar);
        integration.InitiateOAuth();

        var payload = JsonSerializer.Serialize(new
        {
            AccessToken = "access-token",
            RefreshToken = refreshToken,
            ExpiresAtUtc = expiresAt,
        });
        integration.MarkConnected(
            OAuthCredential.From(new FakePractitionerCredentialEncryptionService().Encrypt(payload, ActorId)));
        await repository.AddAsync(integration, CancellationToken.None);

        return (repository, integration);
    }

    private static StoredCredential StoredPayload(PractitionerIntegration integration)
    {
        var plaintext = new FakePractitionerCredentialEncryptionService()
            .Decrypt(integration.Credential!.Value.EncryptedValue, integration.ActorId);
        return JsonSerializer.Deserialize<StoredCredential>(plaintext)!;
    }

    private sealed record StoredCredential(string AccessToken, string? RefreshToken, DateTimeOffset? ExpiresAtUtc);
}
