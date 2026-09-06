using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using System.Net.Http.Headers;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #4521 — Meta's deauthorize callback. As with the deletion callback beside it, the signature IS the
/// authentication: the payload names a Facebook user id and the endpoint mutates that account's logins,
/// so an endpoint that skips verification lets anyone who can guess a Facebook id strip a stranger's
/// sign-in. Every refusal case is therefore paired with the accepting control in the same class — a
/// guard that rejects everything would otherwise look identical to a guard that works.
/// </summary>
public sealed class MetaDeauthorizeCallbackTests(MetaDeletionWebFactory factory)
    : IClassFixture<MetaDeletionWebFactory>
{
    private const string AppSecret = "test-app-secret";
    private const string Route = "/account/facebook-deauthorize";

    // One host for the whole class, not one per [Fact] (#5256): booting the app costs ~4s and every
    // test here isolates itself by DATA — a fresh GUID email and a fresh Facebook provider key —
    // never by having its own host. The one test that boots WITHOUT an app secret configured is a
    // different host by definition and keeps its own.
    private readonly MetaDeletionWebFactory _factory = factory;

    /// <summary>
    /// The control for every refusal below, and the point of the whole endpoint: a verified callback
    /// actually removes the link, so the security settings page stops offering a Facebook sign-in.
    /// </summary>
    [Fact]
    public async Task ValidSignature_UnlinksFacebook_WhenTheAccountKeepsAnotherWayIn()
    {
        var (userId, providerKey) = await SeedUserWithFacebookLoginAsync(_factory, withPassword: true);

        using var client = _factory.CreateClient();
        var response = await client.PostAsync(Route, SignedRequestFor(providerKey));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(await HasFacebookLoginAsync(_factory, userId));
    }

    /// <summary>
    /// The deliberate decision this task had to make, and the one case where doing nothing is right.
    /// Deauthorising is not a request to lose the account: Meta re-runs its permission dialog and
    /// re-issues the SAME app-scoped user id, so the kept link still signs the person in. Removing the
    /// only credential would lock them out of an account they never asked to leave — the same
    /// last-credential guard the in-app unlink button already applies.
    /// </summary>
    [Fact]
    public async Task ValidSignature_KeepsTheLink_WhenFacebookIsTheOnlyCredential()
    {
        var (userId, providerKey) = await SeedUserWithFacebookLoginAsync(_factory, withPassword: false);

        using var client = _factory.CreateClient();
        var response = await client.PostAsync(Route, SignedRequestFor(providerKey));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(await HasFacebookLoginAsync(_factory, userId));
    }

    /// <summary>
    /// The attack: the payload is well-formed and names a real account; only the SIGNATURE is wrong.
    /// Anyone can construct the payload — nobody without the app secret can sign it. If this passed,
    /// a stranger could strip any account's Facebook login by guessing its Facebook user id.
    /// </summary>
    [Fact]
    public async Task WellFormedPayloadSignedWithTheWrongSecret_IsRefused_AndUnlinksNothing()
    {
        var (userId, providerKey) = await SeedUserWithFacebookLoginAsync(_factory, withPassword: true);

        using var client = _factory.CreateClient();
        var response = await client.PostAsync(
            Route, SignedRequestFor(providerKey, secret: "an-attacker-does-not-have-the-app-secret"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(await HasFacebookLoginAsync(_factory, userId));
    }

    /// <summary>
    /// #3842's lesson: with no app secret configured nothing CAN be verified, so the endpoint must refuse
    /// rather than wave the request through. The request is signed with the EMPTY secret deliberately —
    /// signing with the real one would be refused for a reason that has nothing to do with the guard
    /// under test, and would pass with the guard deleted (the trap #3855's suite documents).
    /// </summary>
    [Fact]
    public async Task WithNoAppSecretConfigured_EvenASignatureMatchingTheEmptySecretIsRefused()
    {
        using var factory = new MetaDeletionWebFactory(configureSecret: false);
        var (userId, providerKey) = await SeedUserWithFacebookLoginAsync(factory, withPassword: true);

        using var client = factory.CreateClient();
        var response = await client.PostAsync(Route, SignedRequestFor(providerKey, secret: string.Empty));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(await HasFacebookLoginAsync(factory, userId));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-signed-request")]
    [InlineData("only-one-part")]
    public async Task MalformedSignedRequest_IsRefused(string signedRequest)
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsync(
            Route,
            new FormUrlEncodedContent([new KeyValuePair<string, string>("signed_request", signedRequest)]));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    /// <summary>
    /// #4318's shape, inherited with the shared reader: an anonymous internet-facing endpoint must treat
    /// an unreadable body as ordinary traffic, not throw. A 500 here writes an Error line that pages the
    /// prod incidents topic. Both cases are asserted because the content-type check alone leaves the
    /// multipart-without-boundary 500 one header away.
    /// </summary>
    [Theory]
    [InlineData("application/json")]
    [InlineData("multipart/form-data")]
    public async Task ARequestBodyThatIsNotAReadableForm_IsRefused_WithoutThrowing(string contentType)
    {
        using var client = _factory.CreateClient();

        using var content = new StringContent("signed_request=whatever");
        content.Headers.ContentType = new MediaTypeHeaderValue(contentType);

        var response = await client.PostAsync(Route, content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    /// <summary>
    /// Meta retries a delivery it did not get a clean response to, and by then the link is already gone.
    /// The retry must still answer OK — a 404 or a throw would have Meta retry forever.
    /// </summary>
    [Fact]
    public async Task ARetryAfterTheLinkIsGone_StillAnswersOk()
    {
        var (_, providerKey) = await SeedUserWithFacebookLoginAsync(_factory, withPassword: true);

        using var client = _factory.CreateClient();
        var first = await client.PostAsync(Route, SignedRequestFor(providerKey));
        var second = await client.PostAsync(Route, SignedRequestFor(providerKey));

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
    }

    /// <summary>
    /// A correctly signed request naming nobody we know is a normal outcome, not a fault, and must not be
    /// distinguishable from the known-account answer — otherwise the endpoint is an account-existence
    /// oracle keyed by Facebook user id.
    /// </summary>
    [Fact]
    public async Task ValidSignatureForAnUnknownUser_StillAnswersOk()
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsync(Route, SignedRequestFor("nobody-here-999"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>
    /// #4521 — the regression this whole design exists for, and the one a reader is most likely to think
    /// is someone else's test. Meta fires BOTH callbacks for "remove the app AND delete my data", in no
    /// guaranteed order, and the deletion callback's only key is the login row that deauthorize removes.
    /// Without the retained id, an erasure arriving second finds nobody, opens NOTHING, and still answers
    /// Meta with a confirmation code — a GDPR erasure that silently does not happen, on the commonest path.
    ///
    /// The assertion is that a privacy request really exists, not that the response looked fine: the
    /// broken version returns a perfectly well-formed 200 with a code that resolves to nothing.
    /// </summary>
    [Fact]
    public async Task AfterDeauthorizeUnlinks_ADeletionRequestForTheSameIdStillOpens()
    {
        var (userId, providerKey) = await SeedUserWithFacebookLoginAsync(_factory, withPassword: true);

        using var client = _factory.CreateClient();

        var deauthorize = await client.PostAsync(Route, SignedRequestFor(providerKey));
        Assert.Equal(HttpStatusCode.OK, deauthorize.StatusCode);
        Assert.False(await HasFacebookLoginAsync(_factory, userId));

        var deletion = await client.PostAsync("/account/facebook-data-deletion", SignedRequestFor(providerKey));
        Assert.Equal(HttpStatusCode.OK, deletion.StatusCode);

        Assert.True(
            await HasAnyDeletionRequestAsync(_factory, userId),
            "the erasure request must be recorded against the real account, not silently dropped");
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

    /// <summary>
    /// <paramref name="withPassword"/> is the whole difference between the two behaviours under test:
    /// a password is the "another way in" that makes unlinking safe.
    /// </summary>
    private static async Task<(Guid UserId, string ProviderKey)> SeedUserWithFacebookLoginAsync(
        MetaDeletionWebFactory factory, bool withPassword)
    {
        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var email = $"meta-deauth-{Guid.NewGuid():N}@flowos.local";

        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For(email), email);
        user.EmailConfirmed = true;

        var created = withPassword
            ? await userManager.CreateAsync(user, "Str0ng!Passw0rd")
            : await userManager.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));

        var providerKey = $"fb-{Guid.NewGuid():N}";
        var linked = await userManager.AddLoginAsync(user, new UserLoginInfo("Facebook", providerKey, "Facebook"));
        Assert.True(linked.Succeeded, string.Join("|", linked.Errors.Select(e => e.Description)));

        return (user.Id, providerKey);
    }

    private static async Task<bool> HasFacebookLoginAsync(MetaDeletionWebFactory factory, Guid userId)
    {
        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = await userManager.FindByIdAsync(userId.ToString());
        Assert.NotNull(user);

        var logins = await userManager.GetLoginsAsync(user);
        return logins.Any(l => l.LoginProvider == "Facebook");
    }
}
