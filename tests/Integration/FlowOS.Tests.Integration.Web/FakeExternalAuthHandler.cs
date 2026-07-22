using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// Test harness for external (Google/Facebook) sign-in. The real callbacks read the completed
/// external login through <c>SignInManager.GetExternalLoginInfoAsync()</c>, which authenticates
/// <see cref="IdentityConstants.ExternalScheme"/> and reconstructs an <c>ExternalLoginInfo</c> from
/// the resulting principal's <see cref="ClaimTypes.NameIdentifier"/> (the provider key) plus the
/// <c>LoginProvider</c> stored in the auth properties. There is no way to reach the new-account
/// provisioning branch without that; a live OAuth round-trip is not available in tests.
///
/// This handler stands in for the external cookie: a request carrying the <see cref="ProviderHeader"/>
/// and <see cref="ProviderKeyHeader"/> headers authenticates as a completed external login, with an
/// optional email/name claim. A request without them yields <see cref="AuthenticateResult.NoResult"/>,
/// so <c>GetExternalLoginInfoAsync</c> returns null exactly as it would with no external cookie.
///
/// Wire it in a <c>WebApplicationFactory</c> by pointing the ExternalScheme builder at this handler
/// (see <c>SocialSignupProvisioningTests.SocialSignupWebFactory</c>).
/// </summary>
internal sealed class FakeExternalAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string ProviderHeader = "X-Ext-Provider";
    public const string ProviderKeyHeader = "X-Ext-Key";
    public const string EmailHeader = "X-Ext-Email";
    public const string NameHeader = "X-Ext-Name";

    // The key SignInManager writes into the external auth properties and reads back in
    // GetExternalLoginInfoAsync. It is a private const there, mirrored here on purpose.
    private const string LoginProviderKey = "LoginProvider";

    public FakeExternalAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var provider = Request.Headers[ProviderHeader].ToString();
        var providerKey = Request.Headers[ProviderKeyHeader].ToString();
        if (string.IsNullOrEmpty(provider) || string.IsNullOrEmpty(providerKey))
            return Task.FromResult(AuthenticateResult.NoResult());

        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, providerKey) };

        var email = Request.Headers[EmailHeader].ToString();
        if (!string.IsNullOrEmpty(email))
            claims.Add(new Claim(ClaimTypes.Email, email));

        var name = Request.Headers[NameHeader].ToString();
        if (!string.IsNullOrEmpty(name))
            claims.Add(new Claim(ClaimTypes.Name, name));

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, IdentityConstants.ExternalScheme));
        var properties = new AuthenticationProperties();
        properties.Items[LoginProviderKey] = provider;

        var ticket = new AuthenticationTicket(principal, properties, Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
