// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Auth;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #10222 / DEC-401 — the review account's phone-gate exemption is a CLAIM, and the claim's whole safety is that its
// ABSENCE is the gated state: it exists only while the flag is on AND the expiry has not passed.
public sealed class FlowOsUserClaimsPrincipalFactoryTests
{
    private const string ReviewExemption = "review_exemption";
    private const string PhoneConfirmed = "phone_confirmed";

    private static readonly DateTimeOffset Now = new(2026, 11, 12, 12, 0, 0, TimeSpan.Zero);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static FlowOSUser ReviewAccount(DateTimeOffset expiresAt)
    {
        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380501234567"), "reviewer@example.com");
        user.PasswordHash = "hashed-password";
        user.MarkAsReviewAccount(Now.AddDays(-1), expiresAt);
        return user;
    }

    private static async Task<ClaimsPrincipal> Principal(FlowOSUser user, bool? flagOn, DateTimeOffset now)
    {
        var users = Substitute.For<UserManager<FlowOSUser>>(
            Substitute.For<IUserStore<FlowOSUser>>(), null, null, null, null, null, null, null, null);
        users.GetUserIdAsync(user).Returns(user.Id.ToString());
        users.GetUserNameAsync(user).Returns(user.UserName);
        var roles = Substitute.For<RoleManager<FlowOSRole>>(Substitute.For<IRoleStore<FlowOSRole>>(), null, null, null, null);

        IReleaseFlagGate? gate = null;
        if (flagOn is { } on)
        {
            gate = Substitute.For<IReleaseFlagGate>();
            gate.IsEnabled(ReleaseFlags.AccountReviewAccount).Returns(on);
        }

        var factory = new FlowOsUserClaimsPrincipalFactory(users, roles, Options.Create(new IdentityOptions()), gate, new FixedClock(now));
        return await factory.CreateAsync(user);
    }

    [Fact]
    public async Task AReviewAccountInsideItsWindow_WithTheFlagOn_GetsTheExemptionClaim()
    {
        var principal = await Principal(ReviewAccount(Now.AddDays(29)), flagOn: true, Now);

        Assert.True(principal.HasClaim(ReviewExemption, "true"));
    }

    [Fact]
    public async Task TheExemptionIsNeverLentAsPhoneConfirmed()
    {
        var principal = await Principal(ReviewAccount(Now.AddDays(29)), flagOn: true, Now);

        Assert.False(principal.HasClaim(c => c.Type == PhoneConfirmed));
    }

    [Fact]
    public async Task AReviewAccountPastItsExpiry_GetsNoExemptionClaim()
    {
        var expiry = Now.AddDays(1);
        var principal = await Principal(ReviewAccount(expiry), flagOn: true, expiry);

        Assert.False(principal.HasClaim(c => c.Type == ReviewExemption));
    }

    [Fact]
    public async Task WithTheFlagOff_AReviewAccountGetsNoExemptionClaim()
    {
        var principal = await Principal(ReviewAccount(Now.AddDays(29)), flagOn: false, Now);

        Assert.False(principal.HasClaim(c => c.Type == ReviewExemption));
    }

    [Fact]
    public async Task WithNoFlagGate_AReviewAccountGetsNoExemptionClaim()
    {
        var principal = await Principal(ReviewAccount(Now.AddDays(29)), flagOn: null, Now);

        Assert.False(principal.HasClaim(c => c.Type == ReviewExemption));
    }

    [Fact]
    public async Task AnOrdinaryAccount_GetsNoExemptionClaim_EvenWithTheFlagOn()
    {
        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380501234567"), "person@example.com");

        var principal = await Principal(user, flagOn: true, Now);

        Assert.False(principal.HasClaim(c => c.Type == ReviewExemption));
    }

    [Fact]
    public async Task ARevokedReviewAccount_GetsNoExemptionClaim()
    {
        var user = ReviewAccount(Now.AddDays(29));
        user.RevokeReviewAccount();

        var principal = await Principal(user, flagOn: true, Now);

        Assert.False(principal.HasClaim(c => c.Type == ReviewExemption));
    }
}
