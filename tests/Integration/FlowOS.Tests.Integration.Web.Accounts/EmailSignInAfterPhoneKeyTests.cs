// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #5214 — since #5135 made UserName the canonical phone (FlowOSUser.CreatePlatformUser), HandleLogin
/// kept calling PasswordSignInAsync(request.Email, …), which resolves by NormalizedUserName with no
/// email fallback. Every account created after #5135 could register but never sign back in with the
/// email address the login form asks for.
///
/// The HTTP-level tests below are the proof that matters: posting the real door with the real
/// email succeeds end to end, and the refusal cases now go through the door too.
///
/// flowos-ops#1829 root cause, for the record: this was never a test-host defect. Minimal APIs'
/// `[FromForm]` binding for a complex type (here, the positional record `LoginRequest`) requires a
/// form VALUE for every constructor parameter — `string?` only makes the C# call site nullable, it
/// does not make the parameter optional for this binder. A POST missing one of the record's fields
/// (here, `ReturnUrl`, which `PostLoginAsync` originally never sent) never reaches `HandleLogin` at
/// all: `RequestDelegateFactory`'s generated form-binding code sets `Response.StatusCode = 400`
/// directly and returns, which is why no exception ever surfaced and the handler's own
/// `Console.WriteLine` at entry never printed. Production is unaffected — the real sign-in form
/// carries a hidden `ReturnUrl` input (`SignInPage.razor`), so every real submission supplies it.
///
/// A second, compounding finding: `UseStatusCodePagesWithRedirects` turns that 400 into a redirect to
/// `/error/400`, and `SignInWithTheRegisteredEmail_Succeeds`/`SignInWithThePhoneKeyItself_StillSucceeds`
/// asserted only `HttpStatusCode.Redirect` + `DoesNotContain("error=", location)` — which `/error/400`
/// also satisfies (no `=` in that path). Both tests were passing without ever reaching `HandleLogin`'s
/// success branch. Fixed to assert the exact landing page (`/me/feed`, `AuthenticatedHome`), which in
/// turn required giving `AccountKeyWebFactory` its own writable DataProtection key path — the first
/// real sign-in through this factory needs one to issue the auth cookie, and nothing before this fix
/// ever got far enough to need it.
/// </summary>
public sealed class EmailSignInAfterPhoneKeyTests : IClassFixture<AccountKeyWebFactory>
{
    private const string Password = "Str0ng!Passw0rd";

    private readonly AccountKeyWebFactory _factory;

    public EmailSignInAfterPhoneKeyTests(AccountKeyWebFactory factory) => _factory = factory;

    [Fact]
    public async Task SignInWithTheRegisteredEmail_Succeeds()
    {
        const string email = "door-email@example.com";
        await CreateUserAsync(AccountPhoneKey.Create("+380671110011"), email);

        var response = await PostLoginAsync(email, Password);

        // Exactly "/me/feed" (AccountEndpoints.AuthenticatedHome, #6368), not merely "doesn't say error=" —
        // a converted-400 redirect to "/error/400" would ALSO have satisfied a "doesn't contain
        // error=" check (there is no "=" in that path), which is exactly how flowos-ops#1829's
        // [FromForm] defect went unnoticed here: this test was passing for the wrong reason.
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/me/feed", response.Headers.Location?.OriginalString);
    }

    // The phone is still a valid door — a person who happens to type it must not be locked out either.
    [Fact]
    public async Task SignInWithThePhoneKeyItself_StillSucceeds()
    {
        var key = AccountPhoneKey.Create("+380672220022");
        await CreateUserAsync(key, "door-phone@example.com");

        var response = await PostLoginAsync(key.Value, Password);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/me/feed", response.Headers.Location?.OriginalString);
    }

    // Control: an email nobody registered must not resolve to an account, and the AccountPhoneKey
    // fallback on an email-shaped string must fail closed rather than throw — exactly the two steps
    // HandleLogin takes before it gives up and returns SignInResult.Failed.
    [Fact]
    public async Task UnknownEmail_ResolvesToNoAccount_AndThePhoneFallbackFailsClosed()
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = await users.FindByEmailAsync("nobody-here@example.com");
        Assert.Null(user);
        Assert.False(AccountPhoneKey.TryCreate("nobody-here@example.com", out _));
    }

    // Control: the fix must resolve the right account, not simply stop checking the password.
    [Fact]
    public async Task RegisteredEmail_WithTheWrongPassword_DoesNotSignIn()
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<FlowOSUser>>();

        const string email = "door-wrong-password@example.com";
        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380673330033"), email);
        var created = await users.CreateAsync(user, Password);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));

        var resolved = await users.FindByEmailAsync(email);
        Assert.NotNull(resolved);

        var result = await signIn.CheckPasswordSignInAsync(resolved!, "NotTheRealPassword1!", lockoutOnFailure: false);

        Assert.False(result.Succeeded);
    }

    // flowos-ops#1829 — the HTTP-level negative-path coverage #5214 originally wanted, now that the
    // door's own [FromForm] pitfall (see the class doc) is understood rather than worked around.
    [Fact]
    public async Task RegisteredEmail_WithTheWrongPassword_IsRefused_ThroughTheHttpDoor()
    {
        const string email = "door-wrong-password-http@example.com";
        await CreateUserAsync(AccountPhoneKey.Create("+380674440044"), email);

        var response = await PostLoginAsync(email, "NotTheRealPassword1!");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/account/sign-in", response.Headers.Location?.OriginalString);
        Assert.Contains("error=invalid", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task UnknownEmail_IsRefused_ThroughTheHttpDoor()
    {
        var response = await PostLoginAsync("nobody-here-http@example.com", Password);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/account/sign-in", response.Headers.Location?.OriginalString);
        Assert.Contains("error=invalid", response.Headers.Location?.OriginalString);
    }

    // #10610 / DEC-294 K-D2 — seven wrong attempts answer the same for a known and an unknown address;
    // `locked` is for someone who proved the password.
    [Fact]
    public async Task ManyWrongAttempts_AnswerTheSame_ForAKnownAndAnUnknownAddress()
    {
        const string known = "door-lockout-known@example.com";
        await CreateUserAsync(AccountPhoneKey.Create("+380675550055"), known);

        for (var attempt = 1; attempt <= 7; attempt++)
        {
            var forKnown = await PostLoginAsync(known, "NotTheRealPassword1!");
            var forUnknown = await PostLoginAsync("door-lockout-unknown@example.com", "NotTheRealPassword1!");

            Assert.Equal(forUnknown.Headers.Location?.OriginalString, forKnown.Headers.Location?.OriginalString);
            Assert.Contains("error=invalid", forKnown.Headers.Location?.OriginalString);
        }

        var withTheRightPassword = await PostLoginAsync(known, Password);
        Assert.Contains("error=locked", withTheRightPassword.Headers.Location?.OriginalString);
    }

    private async Task CreateUserAsync(AccountPhoneKey key, string email)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = FlowOSUser.CreatePlatformUser(key, email);
        var result = await users.CreateAsync(user, Password);
        Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(e => e.Description)));
    }

    private async Task<HttpResponseMessage> PostLoginAsync(string identifier, string password)
    {
        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        // ReturnUrl must be present even though it's unused by these tests and LoginRequest declares
        // it `string?` — see the class doc. Omitting it from the form entirely (not just leaving it
        // empty) makes RequestDelegateFactory's [FromForm] binder short-circuit with a 400 before
        // HandleLogin ever runs.
        return await client.PostAsync("/account/login", new FormUrlEncodedContent(
        [
            new("Email", identifier),
            new("Password", password),
            new("ReturnUrl", ""),
        ]));
    }
}
