// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// D52-X95 (#12891) — a guest of a «Шукаю» form gives name and number in the form's sheet: the door answers back to the form (never the sign-in page),
/// a new account takes the given name and skips the name gate, and a form without a name is refused before any code is sent.
/// </summary>
public sealed class SeekFormPhoneDoorTests(RegisterFacetWebFactory factory) : IClassFixture<RegisterFacetWebFactory>
{
    private const string Phone = "+380501234567";
    private const string Form = "/s/demo/%D1%88%D1%83%D0%BA%D0%B0%D1%8E?what=yoga&send=1";

    private readonly RegisterFacetWebFactory _factory = Fresh(factory);

    private static RegisterFacetWebFactory Fresh(RegisterFacetWebFactory factory)
    {
        factory.Sms.Sent.Clear();
        return factory.ResetPlatformStore();
    }

    private HttpClient NewClient() => _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, string? name) =>
        client.PostAsync("/account/sign-in/phone", new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("PhoneNumber", Phone),
            new KeyValuePair<string, string>("DisplayName", name ?? string.Empty),
            new KeyValuePair<string, string>("ReturnUrl", Form),
        ]));

    [Fact]
    public async Task ASend_WithoutAName_ComesBackToTheForm_AndSendsNoCode()
    {
        using var client = NewClient();

        var refused = await SendAsync(client, " ");

        var to = refused.Headers.Location?.OriginalString;
        Assert.StartsWith("/s/demo/%D1%88%D1%83%D0%BA%D0%B0%D1%8E?", to);
        Assert.Contains("phone=phone", to);
        Assert.Contains("phoneError=display_name_required", to);
        Assert.DoesNotContain("send=1", to);
        Assert.Empty(_factory.Sms.Sent);
    }

    [Fact]
    public async Task ANewNumber_WithAName_IsNamedAtOnce_AndGoesBackToTheForm()
    {
        using var client = NewClient();

        var sent = await SendAsync(client, "Anna Lis");
        var to = sent.Headers.Location?.OriginalString;
        Assert.Contains("phone=code", to);
        Assert.DoesNotContain("/account/sign-in", to);
        // The form's page never receives the door's `/account` cookie, so the code step reads the number and the wait from this one.
        Assert.Contains(sent.Headers.GetValues("Set-Cookie"), c => c.StartsWith("flowos_seek_door=", StringComparison.Ordinal) && c.Contains("path=/;", StringComparison.OrdinalIgnoreCase));

        var code = System.Text.RegularExpressions.Regex.Match(Assert.Single(_factory.Sms.Sent).Text, @"\d{4,8}").Value;
        var confirmed = await client.PostAsync("/account/sign-in/phone/confirm",
            new FormUrlEncodedContent([new KeyValuePair<string, string>("Code", code)]));

        var landing = confirmed.Headers.Location?.OriginalString;
        Assert.StartsWith("/s/demo/", landing);
        Assert.Contains("send=1", landing);
        Assert.DoesNotContain("gate=new-account", landing);

        using var scope = _factory.Services.CreateScope();
        var user = await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().FindByNameAsync(Phone);
        Assert.NotNull(user);
    }

    [Fact]
    public async Task APlainDoorReturn_StillGoesToTheSignInPage()
    {
        using var client = NewClient();

        var sent = await client.PostAsync("/account/sign-in/phone", new FormUrlEncodedContent(
            [new KeyValuePair<string, string>("PhoneNumber", Phone)]));

        Assert.StartsWith("/account/sign-in", sent.Headers.Location?.OriginalString);
    }

    // #13407: the attempt's cookie is gone (15 minutes passed), so only the screen knows which form it stands on.
    [Theory]
    [InlineData("/account/sign-in/phone/confirm")]
    [InlineData("/account/sign-in/phone/resend")]
    public async Task AnExpiredAttempt_AnswersBackInTheFormItCameFrom(string door)
    {
        using var client = NewClient();

        var answered = await client.PostAsync(door, new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("Code", "1234"),
            new KeyValuePair<string, string>("ReturnUrl", Form),
        ]));

        var to = answered.Headers.Location?.OriginalString;
        Assert.StartsWith("/s/demo/", to);
        Assert.Contains("phone=phone", to);
        Assert.DoesNotContain("send=1", to);
    }

    [Theory]
    [InlineData("https://elsewhere.example/s/demo")]
    [InlineData("/me/feed")]
    public async Task AnExpiredAttempt_FollowsNoOtherAddressThanAForm(string returnUrl)
    {
        using var client = NewClient();

        var answered = await client.PostAsync("/account/sign-in/phone/confirm", new FormUrlEncodedContent(
            [new KeyValuePair<string, string>("Code", "1234"), new KeyValuePair<string, string>("ReturnUrl", returnUrl)]));

        Assert.StartsWith("/account/sign-in", answered.Headers.Location?.OriginalString);
    }
}
