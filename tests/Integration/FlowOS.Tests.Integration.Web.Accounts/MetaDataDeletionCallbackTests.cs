using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #3855 — the Meta data-deletion callback. The signature check IS the authentication: the payload names a
/// Facebook user id and the endpoint opens a deletion request against the matching account, so an endpoint
/// that skips verification is a remote account-deletion vulnerability. These tests exist mostly to prove it
/// REFUSES, which is why every refusal case is paired with the accepting control in the same class — a
/// guard that rejects everything would otherwise look identical to a guard that works.
/// </summary>
public sealed class MetaDataDeletionCallbackTests(MetaDeletionWebFactory factory)
    : IClassFixture<MetaDeletionWebFactory>
{
    // One host for the class, not one per [Fact] (#5256) — every test here seeds its own account with a
    // fresh GUID email and provider key, so isolation was never coming from the host. The one test that
    // boots WITHOUT an app secret is a different host by definition and keeps its own.
    private readonly MetaDeletionWebFactory _factory = factory;

    private const string AppSecret = "test-app-secret";

    [Fact]
    public async Task ValidSignature_OpensADeletionRequest_AndReturnsMetasJsonShape()
    {
        var (userId, providerKey) = await SeedUserWithFacebookLoginAsync(_factory);

        using var client = _factory.CreateClient();
        var response = await client.PostAsync(
            "/account/facebook-data-deletion", SignedRequestFor(providerKey));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var code = body.GetProperty("confirmation_code").GetString();
        var url = body.GetProperty("url").GetString();

        Assert.False(string.IsNullOrWhiteSpace(code));
        Assert.Contains("/data-deletion?code=", url, StringComparison.Ordinal);
        Assert.Contains(code!, url, StringComparison.Ordinal);

        // The confirmation code must name a request that actually exists — otherwise the endpoint is
        // answering "accepted" while nothing was recorded, which is the failure the caller cannot see.
        Assert.True(Guid.TryParse(code, out var requestId));
        Assert.True(await HasOpenDeletionRequestAsync(_factory, userId, requestId));
    }

    /// <summary>
    /// #4318 — Meta posts this form-encoded, but the endpoint is anonymous and internet-facing, so a body
    /// with any other Content-Type is ordinary traffic. ReadFormAsync THREW on it and answered 500 (prod,
    /// 2026-08-22T05:43Z), and every Error line prod writes pages the incidents topic. The status is
    /// asserted exactly rather than as "not success", since a 500 is what the defect produced.
    /// </summary>
    [Theory]
    // Not a form type at all — HasFormContentType is false, the observed prod case.
    [InlineData("application/json")]
    // A form type that HasFormContentType ACCEPTS and ReadFormAsync still refuses: multipart with no
    // boundary. Caught in review — the content-type check alone left the same 500 one header away.
    [InlineData("multipart/form-data")]
    public async Task ARequestBodyThatIsNotAReadableForm_IsRefused_WithoutThrowing(string contentType)
    {
        using var client = _factory.CreateClient();

        using var content = new StringContent("signed_request=whatever");
        content.Headers.ContentType = new MediaTypeHeaderValue(contentType);

        var response = await client.PostAsync("/account/facebook-data-deletion", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    /// <summary>
    /// The control for every refusal below. Without it, an inverted check — or a verifier that returns null
    /// unconditionally — passes the whole rejection suite while the callback silently never works, and Meta
    /// would retry forever against an endpoint that can only say no.
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData("not-a-signed-request")]
    [InlineData("only-one-part")]
    public async Task MalformedSignedRequest_IsRefused(string signedRequest)
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsync(
            "/account/facebook-data-deletion",
            new FormUrlEncodedContent([new KeyValuePair<string, string>("signed_request", signedRequest)]));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    /// <summary>
    /// The payload is well-formed and names a real user; only the SIGNATURE is wrong. This is the attack —
    /// anyone can construct the payload, nobody without the app secret can sign it.
    /// </summary>
    [Fact]
    public async Task WellFormedPayloadSignedWithTheWrongSecret_IsRefused_AndOpensNothing()
    {
        var (userId, providerKey) = await SeedUserWithFacebookLoginAsync(_factory);

        using var client = _factory.CreateClient();
        var response = await client.PostAsync(
            "/account/facebook-data-deletion",
            SignedRequestFor(providerKey, secret: "an-attacker-does-not-have-the-app-secret"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(await HasAnyDeletionRequestAsync(_factory, userId));
    }

    /// <summary>
    /// #3842's lesson one layer down: with no app secret configured, nothing CAN be verified, so the
    /// endpoint must refuse rather than wave the request through. A verifier that treats "no secret" as
    /// "no check needed" turns an unconfigured deployment into an open deletion endpoint.
    ///
    /// **The request here is signed with the EMPTY secret, and that detail is the whole test.** The first
    /// version signed with the real one and passed even with the missing-secret guard deleted — because an
    /// empty HMAC key still fails to match a signature made with a real key, so it refused for a reason
    /// that had nothing to do with the guard under test. Caught by mutating the guard, not by reading it.
    /// An attacker who knows the secret is unset signs with the empty key; that is the request that must
    /// be refused, and only the guard can refuse it.
    /// </summary>
    [Fact]
    public async Task WithNoAppSecretConfigured_EvenASignatureMatchingTheEmptySecretIsRefused()
    {
        using var factory = new MetaDeletionWebFactory(configureSecret: false);
        var (userId, providerKey) = await SeedUserWithFacebookLoginAsync(factory);

        using var client = factory.CreateClient();
        var response = await client.PostAsync(
            "/account/facebook-data-deletion", SignedRequestFor(providerKey, secret: string.Empty));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(await HasAnyDeletionRequestAsync(factory, userId));
    }

    /// <summary>
    /// Meta retries a delivery it did not get a clean response to. A retry must not error — and must hand
    /// back the SAME code, or the person's status URL from the first response silently stops working.
    /// </summary>
    [Fact]
    public async Task ARetryIsIdempotent_AndKeepsTheSameConfirmationCode()
    {
        var (_, providerKey) = await SeedUserWithFacebookLoginAsync(_factory);

        using var client = _factory.CreateClient();
        var first = await client.PostAsync("/account/facebook-data-deletion", SignedRequestFor(providerKey));
        var second = await client.PostAsync("/account/facebook-data-deletion", SignedRequestFor(providerKey));

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        var firstCode = (await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("confirmation_code").GetString();
        var secondCode = (await second.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("confirmation_code").GetString();

        Assert.Equal(firstCode, secondCode);
    }

    /// <summary>
    /// A correctly signed request naming nobody we know is a normal outcome, not a fault: the person may
    /// never have linked Facebook here. A 500 would have Meta retry forever over an account that does not
    /// exist, and a distinguishable answer would make this an account-existence oracle.
    /// </summary>
    [Fact]
    public async Task ValidSignatureForAnUnknownUser_StillConfirms()
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsync(
            "/account/facebook-data-deletion", SignedRequestFor("nobody-here-999"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("confirmation_code").GetString()));
    }

    private static FormUrlEncodedContent SignedRequestFor(string providerKey, string secret = AppSecret)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            algorithm = "HMAC-SHA256",
            user_id = providerKey,
        });

        var payloadPart = Base64Url(payload);
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var signaturePart = Base64Url(hmac.ComputeHash(Encoding.ASCII.GetBytes(payloadPart)));

        return new FormUrlEncodedContent(
            [new KeyValuePair<string, string>("signed_request", $"{signaturePart}.{payloadPart}")]);
    }

    private static string Base64Url(byte[] bytes)
        => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static async Task<(Guid UserId, string ProviderKey)> SeedUserWithFacebookLoginAsync(
        MetaDeletionWebFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var email = $"meta-deletion-{Guid.NewGuid():N}@flowos.local";

        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For(email), email);
        user.EmailConfirmed = true;
        var created = await userManager.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));

        var providerKey = $"fb-{Guid.NewGuid():N}";
        var linked = await userManager.AddLoginAsync(user, new UserLoginInfo("Facebook", providerKey, "Facebook"));
        Assert.True(linked.Succeeded, string.Join("|", linked.Errors.Select(e => e.Description)));

        return (user.Id, providerKey);
    }

    private static async Task<bool> HasOpenDeletionRequestAsync(
        MetaDeletionWebFactory factory, Guid userId, Guid requestId)
    {
        var request = await FindRequestAsync(factory, requestId);
        return request is not null
            && request.ActorId.Value == userId
            && request.Status == Modules.Platform.Domain.Privacy.PrivacyRequestStatus.Requested;
    }

    private static async Task<bool> HasAnyDeletionRequestAsync(MetaDeletionWebFactory factory, Guid userId)
    {
        using var scope = factory.Services.CreateScope();
        var repository = scope.ServiceProvider
            .GetRequiredService<Modules.Platform.Application.Privacy.IPrivacyRequestRepository>();
        var all = await repository.GetAllByActorAsync(
            new BuildingBlocks.Domain.Platform.PlatformActorId(userId), CancellationToken.None);
        return all.Count > 0;
    }

    private static async Task<Modules.Platform.Domain.Privacy.PrivacyRequest?> FindRequestAsync(
        MetaDeletionWebFactory factory, Guid requestId)
    {
        using var scope = factory.Services.CreateScope();
        var repository = scope.ServiceProvider
            .GetRequiredService<Modules.Platform.Application.Privacy.IPrivacyRequestRepository>();
        return await repository.FindByIdAsync(
            new Modules.Platform.Domain.Privacy.PrivacyRequestId(requestId), CancellationToken.None);
    }
}

/// <summary>
/// <see cref="SocialLinkWebFactory"/> (in-memory Platform store + seeded-user auth) plus the Facebook app
/// secret, which is what the callback verifies against. <paramref name="configureSecret"/> exists so the
/// unconfigured case is a real boot of the app, not a mocked branch.
/// </summary>
public sealed class MetaDeletionWebFactory : SocialLinkWebFactory
{
    private readonly bool _configureSecret;

    // xUnit builds a class fixture through a parameterless constructor and refuses a type that has
    // more than one PUBLIC one, so the configured host — the case every test but one wants — is the
    // public constructor and the switch is internal. The fixture is the point: this host boots once
    // per class instead of once per [Fact] (#5256).
    public MetaDeletionWebFactory() : this(configureSecret: true) { }

    internal MetaDeletionWebFactory(bool configureSecret) => _configureSecret = configureSecret;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        if (_configureSecret)
        {
            builder.UseSetting("Auth:Social:Facebook:AppId", "test-app-id");
            builder.UseSetting("Auth:Social:Facebook:AppSecret", "test-app-secret");
        }

        base.ConfigureWebHost(builder);
    }
}
