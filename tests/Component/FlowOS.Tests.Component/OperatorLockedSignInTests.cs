using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Account;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #5976 / DEC-141 §5 — the operator's lock at the door: no session is minted for a locked account by ANY sign-in
// path, and what the person is shown is decided in one place and never leaks the reason of a compromise lock.
public sealed class OperatorLockedSignInTests
{
    private const string Reason = "spam sent in the studio's name";

    private static FlowOSUser NewUser() =>
        FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380501234567"), "person@example.com");

    private static FlowOSSignInManager NewSignInManager()
    {
        var store = Substitute.For<IUserStore<FlowOSUser>>();
        var users = Substitute.For<UserManager<FlowOSUser>>(store, null, null, null, null, null, null, null, null);
        return new FlowOSSignInManager(
            users,
            Substitute.For<IHttpContextAccessor>(),
            Substitute.For<IUserClaimsPrincipalFactory<FlowOSUser>>(),
            Options.Create(new IdentityOptions()),
            NullLogger<SignInManager<FlowOSUser>>.Instance,
            Substitute.For<IAuthenticationSchemeProvider>(),
            Substitute.For<IUserConfirmation<FlowOSUser>>(),
            Substitute.For<IKnownDeviceSignInRecorder>());
    }

    private static DefaultHttpContext NewHttpContext()
    {
        var services = new ServiceCollection().AddDataProtection().Services.BuildServiceProvider();
        return new DefaultHttpContext { RequestServices = services };
    }

    // The point of the choke point: SignInAsync is what ~nine doors call after their own proof, and it has
    // never consulted Identity's lockout. This is the path a lock that only set LockoutEnd would have missed.
    [Theory]
    [InlineData(AccountLockKind.Violation)]
    [InlineData(AccountLockKind.Compromise)]
    public async Task SignInAsync_ForAnOperatorLockedAccount_IsRefused(AccountLockKind kind)
    {
        var user = NewUser();
        user.LockByOperator(kind, Reason);

        var ex = await Assert.ThrowsAsync<OperatorLockedSignInException>(
            () => NewSignInManager().SignInAsync(user, isPersistent: false));

        Assert.Equal(kind, ex.Kind);
    }

    [Fact]
    public async Task SignInAsync_ForAnAccountUnderIdentitysOwnLockout_IsNotRefusedAsAnOperatorLock()
    {
        // Brute-force lockout keeps its own message (`locked`); only an operator's lock is this door's business.
        var user = NewUser();
        user.LockoutEnabled = true;
        user.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(15);

        var thrown = await Record.ExceptionAsync(() => NewSignInManager().SignInAsync(user, isPersistent: false));

        Assert.IsNotType<OperatorLockedSignInException>(thrown);
    }

    [Fact]
    public async Task Middleware_ForAViolation_RedirectsWithTheCodeOnly_AndCarriesTheReasonInAProtectedCookie()
    {
        var http = NewHttpContext();
        var middleware = new OperatorLockedSignInMiddleware(
            _ => throw new OperatorLockedSignInException(AccountLockKind.Violation, Reason),
            NullLogger<OperatorLockedSignInMiddleware>.Instance);

        await middleware.InvokeAsync(http);

        var location = http.Response.Headers.Location.ToString();
        Assert.Equal("/account/sign-in?error=locked_operator", location);
        Assert.DoesNotContain(Reason, location, StringComparison.OrdinalIgnoreCase);

        var setCookie = http.Response.Headers.SetCookie.ToString();
        Assert.Contains(OperatorLockNoticeCookie.Name, setCookie);
        Assert.DoesNotContain(Reason, setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
    }

    // The neutral message is the whole point of the Compromise kind: nothing the operator wrote may reach
    // the response in ANY form — not the redirect, not a cookie.
    [Fact]
    public async Task Middleware_ForACompromise_RedirectsToTheNeutralCode_AndWritesNothingElse()
    {
        var http = NewHttpContext();
        var middleware = new OperatorLockedSignInMiddleware(
            _ => throw new OperatorLockedSignInException(AccountLockKind.Compromise, Reason),
            NullLogger<OperatorLockedSignInMiddleware>.Instance);

        await middleware.InvokeAsync(http);

        Assert.Equal("/account/sign-in?error=locked_neutral", http.Response.Headers.Location.ToString());
        Assert.True(StringValues.IsNullOrEmpty(http.Response.Headers.SetCookie));
    }

    [Fact]
    public async Task Middleware_LetsAnyOtherExceptionThrough()
    {
        var http = NewHttpContext();
        var middleware = new OperatorLockedSignInMiddleware(
            _ => throw new InvalidOperationException("something else"),
            NullLogger<OperatorLockedSignInMiddleware>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() => middleware.InvokeAsync(http));
    }

    [Fact]
    public async Task Middleware_WhenNothingIsThrown_DoesNotTouchTheResponse()
    {
        var http = NewHttpContext();
        var middleware = new OperatorLockedSignInMiddleware(_ => Task.CompletedTask, NullLogger<OperatorLockedSignInMiddleware>.Instance);

        await middleware.InvokeAsync(http);

        Assert.True(StringValues.IsNullOrEmpty(http.Response.Headers.Location));
        Assert.True(StringValues.IsNullOrEmpty(http.Response.Headers.SetCookie));
    }

    [Fact]
    public void NoticeCookie_RoundTrips_AndIsSpentOnceRead()
    {
        var writer = NewHttpContext();
        OperatorLockNoticeCookie.Write(writer, Reason);
        var raw = Microsoft.Net.Http.Headers.SetCookieHeaderValue.Parse(writer.Response.Headers.SetCookie.ToString()).Value.ToString();

        var reader = NewHttpContext();
        reader.RequestServices = writer.RequestServices;
        reader.Request.Headers.Cookie = $"{OperatorLockNoticeCookie.Name}={raw}";

        Assert.Equal(Reason, OperatorLockNoticeCookie.TakeReason(reader));
        Assert.Contains(OperatorLockNoticeCookie.Name, reader.Response.Headers.SetCookie.ToString());
        Assert.Contains("expires=Thu, 01 Jan 1970", reader.Response.Headers.SetCookie.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void NoticeCookie_WithATamperedValue_ReadsAsNoReason()
    {
        var http = NewHttpContext();
        http.Request.Headers.Cookie = $"{OperatorLockNoticeCookie.Name}=not-a-protected-payload";

        Assert.Null(OperatorLockNoticeCookie.TakeReason(http));
    }

    [Fact]
    public void NoticeCookie_WhenAbsent_ReadsAsNoReason()
    {
        Assert.Null(OperatorLockNoticeCookie.TakeReason(NewHttpContext()));
    }
}
