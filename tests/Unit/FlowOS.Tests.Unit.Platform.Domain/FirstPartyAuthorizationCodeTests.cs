using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// ADR-0032 §1-3 — the code is single use, 60 seconds, bound to the client, the exact redirect address and the PKCE challenge.
public sealed class FirstPartyAuthorizationCodeTests
{
    private const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    private const string Challenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";
    private const string Redirect = "https://flowos.in.ua/app-link/callback";

    private static readonly DateTimeOffset At = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);

    private static (FirstPartyAuthorizationCode Code, string Value) Issued()
        => FirstPartyAuthorizationCode.Issue(PlatformActorId.New(), "flowos-shell-android", Redirect, Challenge, "stamp-1", At);

    [Fact]
    public void Issue_StoresTheHashOfTheCode_NotTheCode()
    {
        var (code, value) = Issued();

        Assert.StartsWith(FirstPartySecret.CodePrefix, value);
        Assert.Equal(FirstPartySecret.HashOf(value), code.Hash);
        Assert.NotEqual(value, code.Hash);
        Assert.Equal(At.AddSeconds(60), code.ExpiresAt);
        Assert.Equal("stamp-1", code.SecurityStamp);
    }

    [Fact]
    public void TryRedeem_WithTheRightVerifierClientAndAddress_SpendsTheCodeOnce()
    {
        var (code, _) = Issued();

        Assert.True(code.TryRedeem("flowos-shell-android", Redirect, Verifier, At.AddSeconds(5)));
        Assert.Equal(At.AddSeconds(5), code.UsedAt);
        Assert.False(code.TryRedeem("flowos-shell-android", Redirect, Verifier, At.AddSeconds(6)));
    }

    [Theory]
    [InlineData("wrong-verifier", "flowos-shell-android", Redirect, 5)]
    [InlineData(Verifier, "flowos-shell-ios", Redirect, 5)]
    [InlineData(Verifier, "flowos-shell-android", "https://flowos.in.ua/app-link/other", 5)]
    [InlineData(Verifier, "flowos-shell-android", Redirect + "/", 5)]
    [InlineData(Verifier, "flowos-shell-android", Redirect, 60)]
    public void TryRedeem_RefusesEveryMismatch_AndLeavesTheCodeUnspent(string verifier, string clientId, string redirect, int seconds)
    {
        var (code, _) = Issued();

        Assert.False(code.TryRedeem(clientId, redirect, verifier, At.AddSeconds(seconds)));
        Assert.Null(code.UsedAt);
    }

    [Fact]
    public void Issue_RefusesAChallengeThatIsNotAnS256Hash()
        => Assert.Throws<ArgumentException>(() =>
            FirstPartyAuthorizationCode.Issue(PlatformActorId.New(), "c", Redirect, "short", "stamp-1", At));
}
