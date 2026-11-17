// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #7537 layer 3 / DEC-294 item 2 (D33-D2, K-D2) — the e-mail door is TWO requests: sign-in and sign-up. Sign-in by an
/// address the product does not know keeps the answer <c>invalid</c> — the same word it gives a known address with a
/// wrong password, so the door does not tell «no such e-mail» from «wrong password» — and it creates NOTHING: a typo
/// in the address can never mint somebody else's account. An account comes only from a registration request, which
/// is not this door.
///
/// The controls are the point. «No account was created» passes for a door that is broken and refuses everyone, so the
/// known address with the right password must sign in through the same endpoint; and «the same answer» passes for two
/// doors that both answer a constant, so the wrong-password case is read next to the unknown-address case, not
/// instead of it.
/// </summary>
public sealed class EmailDoorSignInCreatesNothingTests : IClassFixture<ForgotPasswordDoorWebFactory>
{
    private const string Password = "Passw0rd!2026";

    private readonly ForgotPasswordDoorWebFactory _factory;

    public EmailDoorSignInCreatesNothingTests(ForgotPasswordDoorWebFactory factory) => _factory = factory;

    [Fact]
    public async Task SignInByAnUnknownAddress_IsRefusedAsInvalid_AndCreatesNoAccount()
    {
        const string unknown = "typo-in-the-address@flowos.test";
        await CreateAccountAsync("+380671234921", "somebody-else@flowos.test");
        var before = await CountUsersAsync();

        using var client = NewClient();
        var response = await PostLoginAsync(client, unknown, Password);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/account/sign-in?error=invalid", response.Headers.Location!.OriginalString);
        Assert.Equal(before, await CountUsersAsync());
        Assert.Null(await FindByEmailAsync(unknown));
    }

    [Fact]
    public async Task AnUnknownAddress_AndAKnownOneWithAWrongPassword_GetTheSameAnswer()
    {
        const string known = "known-address@flowos.test";
        await CreateAccountAsync("+380671234922", known);

        using var client = NewClient();
        var unknownAnswer = await PostLoginAsync(client, "nobody-at-all@flowos.test", Password);
        var wrongPasswordAnswer = await PostLoginAsync(client, known, "Wr0ng-Password!");

        Assert.Equal(HttpStatusCode.Redirect, unknownAnswer.StatusCode);
        Assert.Equal(unknownAnswer.StatusCode, wrongPasswordAnswer.StatusCode);
        Assert.Equal(
            unknownAnswer.Headers.Location!.OriginalString,
            wrongPasswordAnswer.Headers.Location!.OriginalString);
        Assert.False(
            wrongPasswordAnswer.Headers.Contains("Set-Cookie"),
            "a wrong password must not leave a sign-in cookie behind");
    }

    /// The control for both tests above: the door is not simply refusing everyone.
    [Fact]
    public async Task AKnownAddressWithTheRightPassword_SignsInThroughTheSameDoor()
    {
        const string known = "known-signs-in@flowos.test";
        await CreateAccountAsync("+380671234923", known);

        using var client = NewClient();
        var response = await PostLoginAsync(client, known, Password);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.DoesNotContain("error=", response.Headers.Location!.OriginalString);
        Assert.True(response.Headers.Contains("Set-Cookie"), "a successful sign-in sets the auth cookie");
    }

    private async Task CreateAccountAsync(string phone, string email)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        if (await users.FindByEmailAsync(email) is not null)
            return;

        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create(phone), email);
        var result = await users.CreateAsync(user, Password);
        Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(e => e.Description)));
    }

    private async Task<int> CountUsersAsync()
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().Users.CountAsync();
    }

    private async Task<FlowOSUser?> FindByEmailAsync(string email)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().FindByEmailAsync(email);
    }

    private HttpClient NewClient() =>
        _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });

    private static Task<HttpResponseMessage> PostLoginAsync(HttpClient client, string email, string password) =>
        client.PostAsync(
            "/account/login",
            new FormUrlEncodedContent(
            [
                new KeyValuePair<string, string>("Email", email),
                new KeyValuePair<string, string>("Password", password),

                // Present though empty: omitting the field makes the [FromForm] binder answer 400 before HandleLogin runs
                // (EmailSignInAfterPhoneKeyTests documents it).
                new KeyValuePair<string, string>("ReturnUrl", string.Empty),
            ]));
}
