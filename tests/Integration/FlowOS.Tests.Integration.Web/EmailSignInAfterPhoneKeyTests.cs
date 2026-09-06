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
/// The two HTTP-level tests below are the proof that matters: posting the real door with the real
/// email succeeds end to end. The refusal cases (wrong password, unknown email) are asserted at the
/// service level instead of through the door — an unrelated, pre-existing test-host defect makes
/// `AccountKeyWebFactory` return 400 for ANY `/account/login` POST whose handler reaches the
/// `BuildSignInUrl` error-redirect branch, even on code this issue never touched (confirmed by
/// reproducing it against the untouched "missing fields" branch). Filed as flowos-ops#1829 rather than
/// worked around silently. The service-level checks below exercise the exact same resolution the
/// handler performs (`FindByEmailAsync` → `AccountPhoneKey.TryCreate` fallback → `PasswordSignInAsync`),
/// so the refusal behaviour is still proven, just not through the broken transport.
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

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.DoesNotContain("error=", response.Headers.Location?.OriginalString);
    }

    // The phone is still a valid door — a person who happens to type it must not be locked out either.
    [Fact]
    public async Task SignInWithThePhoneKeyItself_StillSucceeds()
    {
        var key = AccountPhoneKey.Create("+380672220022");
        await CreateUserAsync(key, "door-phone@example.com");

        var response = await PostLoginAsync(key.Value, Password);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.DoesNotContain("error=", response.Headers.Location?.OriginalString);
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

        return await client.PostAsync("/account/login", new FormUrlEncodedContent(
        [
            new("Email", identifier),
            new("Password", password),
        ]));
    }
}
