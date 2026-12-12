using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.KnownDevices;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Account;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12717 / DEC-337 item 5 — the sign-in choke point leaves a known-device mark: what is read from the request, when it is written, and that it can never refuse a sign-in.
public sealed class KnownDeviceSignInTests
{
    private const string Chrome = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36";

    [Theory]
    [InlineData(Chrome, "Chrome · Windows")]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36 Edg/120.0.0.0", "Edge · Windows")]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36 OPR/106.0.0.0", "Opera · Windows")]
    [InlineData("Mozilla/5.0 (X11; Linux x86_64; rv:121.0) Gecko/20100101 Firefox/121.0", "Firefox · Linux")]
    [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 17_2 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.2 Mobile/15E148 Safari/604.1", "Safari · iOS")]
    [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 17_2 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) CriOS/120.0.6099.119 Mobile/15E148 Safari/604.1", "Chrome · iOS")]
    [InlineData("Mozilla/5.0 (Linux; Android 14; SM-S918B) AppleWebKit/537.36 (KHTML, like Gecko) SamsungBrowser/23.0 Chrome/115.0.0.0 Mobile Safari/537.36", "Samsung Internet · Android")]
    [InlineData("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.2 Safari/605.1.15", "Safari · macOS")]
    [InlineData("curl/8.4.0", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void LabelOf_ReadsBrowserAndOs_AndNothingElse(string? userAgent, string expected)
        => Assert.Equal(expected, KnownDeviceSignIn.LabelOf(userAgent));

    [Theory]
    [InlineData("/account/login", SignInWay.EmailAndPassword)]
    [InlineData("/account/passkey/assert", SignInWay.Passkey)]
    [InlineData("/account/telegram-signin/complete", SignInWay.Telegram)]
    [InlineData("/account/google-callback", SignInWay.Google)]
    [InlineData("/account/facebook-callback", SignInWay.Facebook)]
    [InlineData("/account/sign-in/phone/confirm", SignInWay.Phone)]
    [InlineData("/something/else", SignInWay.Phone)]
    public void WayOf_ReadsTheRouteThatRan(string path, SignInWay expected)
        => Assert.Equal(expected, KnownDeviceSignIn.WayOf(new PathString(path)));

    private static FlowOSUser NewUser() => FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380501234567"), "person@example.com");

    private static (KnownDeviceSignInRecorder Recorder, IKnownDeviceRepository Repository) NewRecorder(DefaultHttpContext? http)
    {
        var repository = Substitute.For<IKnownDeviceRepository>();
        var services = new ServiceCollection();
        services.AddSingleton(repository);
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<RecordKnownDeviceSignInHandler>();
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(http);
        return (new KnownDeviceSignInRecorder(accessor, services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), NullLogger<KnownDeviceSignInRecorder>.Instance), repository);
    }

    private static DefaultHttpContext Request(string path = "/account/login", string? cookie = null)
    {
        var http = new DefaultHttpContext();
        http.Request.Path = path;
        http.Request.Headers.UserAgent = Chrome;
        if (cookie is not null)
            http.Request.Headers.Cookie = $"{KnownDeviceSignIn.CookieName}={cookie}";
        return http;
    }

    [Fact]
    public async Task ASignIn_RecordsTheDevice_AndSetsAnHttpOnlyLongLivedMark()
    {
        var user = NewUser();
        var http = Request();
        var (recorder, repository) = NewRecorder(http);

        await recorder.RecordAsync(user, CancellationToken.None);

        await repository.Received(1).AddAsync(
            Arg.Is<KnownDevice>(d => d.ActorId == PlatformActorId.From(user.Id) && d.Label == "Chrome · Windows" && d.Way == SignInWay.EmailAndPassword),
            Arg.Any<CancellationToken>());
        var set = http.Response.Headers.SetCookie.ToString();
        Assert.Contains($"{KnownDeviceSignIn.CookieName}=", set);
        Assert.Contains("httponly", set, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", set, StringComparison.OrdinalIgnoreCase);
        Assert.Contains($"max-age={(int)KnownDeviceSignIn.CookieLifetime.TotalSeconds}", set, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ARefreshOfTheSessionThatIsAlreadyThisPersons_IsNotASignIn_AndRecordsNothing()
    {
        var user = NewUser();
        var http = Request();
        http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user.Id.ToString())], "Identity.Application"));
        var (recorder, repository) = NewRecorder(http);

        await recorder.RecordAsync(user, CancellationToken.None);

        await repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
        Assert.True(Microsoft.Extensions.Primitives.StringValues.IsNullOrEmpty(http.Response.Headers.SetCookie));
    }

    [Fact]
    public async Task AStoreThatFails_NeverFailsTheSignIn_AndSetsNoMark()
    {
        var http = Request();
        var (recorder, repository) = NewRecorder(http);
        repository.AnyAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns<Task<bool>>(_ => throw new InvalidOperationException("db down"));

        var thrown = await Record.ExceptionAsync(() => recorder.RecordAsync(NewUser(), CancellationToken.None));

        Assert.Null(thrown);
        Assert.True(Microsoft.Extensions.Primitives.StringValues.IsNullOrEmpty(http.Response.Headers.SetCookie));
    }

    [Fact]
    public async Task WithoutARequest_NothingIsRecorded()
    {
        var (recorder, repository) = NewRecorder(null);

        await recorder.RecordAsync(NewUser(), CancellationToken.None);

        await repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }
}
