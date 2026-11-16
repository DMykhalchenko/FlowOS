using Xunit;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace FlowOS.Tests.Unit.Platform.Application;

// D32-K9 (#7531): a token made by Identity's real provider, read back — spent and out-of-term are different answers.
public sealed class IdentityTokenDiagnosisTests
{
    private const string Reset = "ResetPassword";

    private readonly EphemeralDataProtectionProvider _dp = new();
    private readonly IOptions<DataProtectionTokenProviderOptions> _options = Options.Create(new DataProtectionTokenProviderOptions());
    private readonly FakeClock _clock = new();
    private readonly FlowOSUser _user = FlowOSUser.CreateReviewAccount("a@b.c");

    public IdentityTokenDiagnosisTests() => _user.SecurityStamp = "stamp-1";

    [Fact]
    public async Task AFreshToken_IsUsable()
    {
        var token = await IssueAsync(Reset);

        Assert.Equal(IdentityTokenFate.Usable, Diagnosis().Diagnose(_user, Reset, token));
    }

    [Fact]
    public async Task ATokenPastItsTerm_IsExpired()
    {
        var token = await IssueAsync(Reset);
        _clock.Advance(_options.Value.TokenLifespan + TimeSpan.FromMinutes(1));

        Assert.Equal(IdentityTokenFate.Expired, Diagnosis().Diagnose(_user, Reset, token));
    }

    [Fact]
    public async Task ATokenWhoseStampMoved_IsUsed()
    {
        var token = await IssueAsync(Reset);
        _user.SecurityStamp = "stamp-2";

        Assert.Equal(IdentityTokenFate.Used, Diagnosis().Diagnose(_user, Reset, token));
    }

    [Fact]
    public async Task ATokenForAnotherPurpose_OrAnotherUser_OrGarbage_IsUnreadable()
    {
        var token = await IssueAsync("EmailConfirmation");
        var other = FlowOSUser.CreateReviewAccount("d@e.f");
        other.SecurityStamp = "stamp-1";

        Assert.Equal(IdentityTokenFate.Unreadable, Diagnosis().Diagnose(_user, Reset, token));
        Assert.Equal(IdentityTokenFate.Unreadable, Diagnosis().Diagnose(other, "EmailConfirmation", token));
        Assert.Equal(IdentityTokenFate.Unreadable, Diagnosis().Diagnose(_user, Reset, "not-a-token"));
    }

    private IdentityTokenDiagnosis Diagnosis() => new(_dp, _options, _clock);

    private async Task<string> IssueAsync(string purpose)
    {
        var provider = new DataProtectorTokenProvider<FlowOSUser>(
            _dp, _options, NullLogger<DataProtectorTokenProvider<FlowOSUser>>.Instance);
        var manager = Substitute.For<UserManager<FlowOSUser>>(
            Substitute.For<IUserStore<FlowOSUser>>(), null, null, null, null, null, null, null, null);
        manager.GetUserIdAsync(_user).Returns(_user.Id.ToString());
        manager.SupportsUserSecurityStamp.Returns(true);
        manager.GetSecurityStampAsync(_user).Returns(Task.FromResult(_user.SecurityStamp!));
        return await provider.GenerateAsync(purpose, manager, _user);
    }

    private sealed class FakeClock : TimeProvider
    {
        private DateTimeOffset _now = TimeProvider.System.GetUtcNow();

        public void Advance(TimeSpan by) => _now += by;

        public override DateTimeOffset GetUtcNow() => _now;
    }
}
