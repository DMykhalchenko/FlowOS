using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Account;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12717 — the choke point decides whether a sign-in is a sign-in: through the REAL SignInManager.SignInAsync, which sets Context.User to the new principal. The decision is read before that, or every sign-in reads as a refresh (#12745 review).
public sealed class KnownDeviceSignInManagerTests
{
    private static FlowOSUser NewUser() => FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380501234567"), "person@example.com");

    private static (FlowOSSignInManager Manager, DefaultHttpContext Http, IKnownDeviceSignInRecorder Recorder) Build(ClaimsPrincipal? alreadyAuthenticated)
    {
        var http = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton(Substitute.For<IAuthenticationService>()).BuildServiceProvider(),
        };
        if (alreadyAuthenticated is not null)
            http.User = alreadyAuthenticated;

        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(http);

        var claims = Substitute.For<IUserClaimsPrincipalFactory<FlowOSUser>>();
        claims.CreateAsync(Arg.Any<FlowOSUser>()).Returns(ci => new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, ci.Arg<FlowOSUser>().Id.ToString())], "Identity.Application")));

        var recorder = Substitute.For<IKnownDeviceSignInRecorder>();
        var manager = new FlowOSSignInManager(
            Substitute.For<UserManager<FlowOSUser>>(Substitute.For<IUserStore<FlowOSUser>>(), null, null, null, null, null, null, null, null),
            accessor, claims, Options.Create(new IdentityOptions()), NullLogger<SignInManager<FlowOSUser>>.Instance,
            Substitute.For<IAuthenticationSchemeProvider>(), Substitute.For<IUserConfirmation<FlowOSUser>>(), recorder);
        return (manager, http, recorder);
    }

    private static ClaimsPrincipal Authenticated(Guid id) => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id.ToString())], "Identity.Application"));

    [Fact]
    public async Task ASignIn_FromAnAnonymousRequest_IsRecorded()
    {
        var user = NewUser();
        var (manager, _, recorder) = Build(alreadyAuthenticated: null);

        await manager.SignInAsync(user, isPersistent: false);

        await recorder.Received(1).RecordAsync(user, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ASignIn_WhileTheSessionIsAlreadyThisPersons_IsARefresh_AndRecordsNothing()
    {
        var user = NewUser();
        var (manager, _, recorder) = Build(Authenticated(user.Id));

        await manager.SignInAsync(user, isPersistent: false);

        await recorder.DidNotReceiveWithAnyArgs().RecordAsync(default!, default);
    }

    [Fact]
    public async Task ASignIn_WhileAnotherPersonIsSignedInOnTheBrowser_IsRecorded()
    {
        var user = NewUser();
        var (manager, _, recorder) = Build(Authenticated(Guid.NewGuid()));

        await manager.SignInAsync(user, isPersistent: false);

        await recorder.Received(1).RecordAsync(user, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ARefusedSignIn_LeavesNoDevice()
    {
        var user = NewUser();
        user.LockByOperator(AccountLockKind.Violation, "spam");
        var (manager, _, recorder) = Build(alreadyAuthenticated: null);

        await Assert.ThrowsAsync<OperatorLockedSignInException>(() => manager.SignInAsync(user, isPersistent: false));

        await recorder.DidNotReceiveWithAnyArgs().RecordAsync(default!, default);
    }
}
