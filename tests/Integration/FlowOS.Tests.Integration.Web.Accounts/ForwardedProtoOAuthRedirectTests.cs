using System.Net;
using System.Web;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #3345 — staging and prod sit behind a TLS-terminating Cloudflare Tunnel that forwards plain http
/// to the container. Without ForwardedHeaders the OAuth challenge builds redirect_uri=http://…, and
/// Facebook rejects the login outright ("flowos isn't using a secure connection"). The scheme is not
/// observable in a screenshot or a log line — only in the Location header of the challenge redirect.
/// </summary>
public sealed class ForwardedProtoOAuthRedirectTests(SocialAuthWebFactory factory) : IClassFixture<SocialAuthWebFactory>
{
    // One host for the class rather than one per [Fact] (#5256) — the assertions are on the redirect a request produces, not on anything the host retains.
    private readonly SocialAuthWebFactory _factory = factory;

    [Fact]
    public async Task FacebookChallenge_WithForwardedProtoHttps_BuildsHttpsRedirectUri()
    {
        var redirectUri = await ChallengeRedirectUriAsync(forwardedProto: "https");

        Assert.StartsWith("https://", redirectUri, StringComparison.Ordinal);
    }

    /// <summary>
    /// The control: the middleware must react to the header, not rewrite every request to https.
    /// Without it this test would pass for the wrong reason (a blanket https scheme), and the one
    /// above would prove nothing.
    /// </summary>
    [Fact]
    public async Task FacebookChallenge_WithoutForwardedProto_KeepsTheRequestScheme()
    {
        var redirectUri = await ChallengeRedirectUriAsync(forwardedProto: null);

        Assert.StartsWith("http://", redirectUri, StringComparison.Ordinal);
    }

    private async Task<string> ChallengeRedirectUriAsync(string? forwardedProto)
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        using var request = new HttpRequestMessage(
            HttpMethod.Get, "/account/facebook-challenge?returnUrl=%2F");
        if (forwardedProto is not null)
            request.Headers.Add("X-Forwarded-Proto", forwardedProto);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        var location = response.Headers.Location;
        Assert.NotNull(location);
        Assert.Equal("www.facebook.com", location.Host);

        var redirectUri = HttpUtility.ParseQueryString(location.Query)["redirect_uri"];
        Assert.False(string.IsNullOrEmpty(redirectUri), "the challenge carried no redirect_uri");
        return redirectUri!;
    }
}

public class SocialAuthWebFactory : WebApplicationFactory<Program>
{
    /// <summary>Whether Auth:Social credentials are supplied, i.e. whether the schemes get registered.</summary>
    protected virtual bool RegisterSocialProviders => true;


    private static readonly Dictionary<string, string?> Settings = new()
    {
        ["ConnectionStrings:Platform"] = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Attendance"] = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Booking"] = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:CRM"] = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:ContentHub"] = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Gamification"] = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Integrations"] = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:LearningPaths"] = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Memberships"] = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Notifications"] = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Payments"] = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Scheduling"] = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Shop"] = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Telegram"] = "Host=localhost;Database=test;Username=test;Password=test",
    };

    private readonly string _keyRoot =
        Path.Combine(Path.GetTempPath(), $"flowos-fwdproto-{Guid.NewGuid():N}");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(Settings));

        // The Facebook scheme is registered only when credentials are present
        // (PlatformInfrastructureExtensions.AddSocialProviders) — without them the challenge throws
        // instead of redirecting and the test says nothing about the scheme. These go through
        // UseSetting, not ConfigureAppConfiguration: Program.cs reads Auth:Social while building the
        // service collection, which happens BEFORE the deferred ConfigureAppConfiguration delegates
        // run, so an in-memory source arrives too late to register the handler.
        //
        // #3842 — leaving them out is a real deployment state (it was staging's), not a broken fixture, so
        // it is a case worth booting rather than a setup step to always perform. UnconfiguredSocialAuthDoorTests
        // flips this off to assert what the doors do when no provider exists.
        if (RegisterSocialProviders)
        {
            builder.UseSetting("Auth:Social:Facebook:AppId", "test-app-id");
            builder.UseSetting("Auth:Social:Facebook:AppSecret", "test-app-secret");
            builder.UseSetting("Auth:Social:Google:ClientId", "test-client-id");
            builder.UseSetting("Auth:Social:Google:ClientSecret", "test-client-secret");
        }

        // The challenge encrypts its correlation/state payload, and the app's configured key ring
        // lives at /var/flowos — not writable from a test run.
        builder.ConfigureTestServices(services =>
        {
            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(_keyRoot, "dp-keys")))
                .SetApplicationName("FlowOS");

            // The platform's flag «verified» (DEC-321, #7585) is read from a database; this host points at none, so a door that asks it
            // would answer 500. These tests are about the door's challenge, not about the flag (SignInProviderVerification* tests are).
            services.AddSingleton<FlowOS.Web.Account.ISignInProviderAvailability, VerifiedSignInProviderAvailability>();
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_keyRoot))
            Directory.Delete(_keyRoot, recursive: true);
    }
}

internal sealed class VerifiedSignInProviderAvailability : FlowOS.Web.Account.ISignInProviderAvailability
{
    public Task<bool> IsVerifiedAsync(FlowOS.Modules.Platform.Domain.SignInProviders.SignInProviderKind provider, CancellationToken cancellationToken) =>
        Task.FromResult(true);
}
