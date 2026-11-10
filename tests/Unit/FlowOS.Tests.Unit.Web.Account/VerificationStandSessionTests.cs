using FlowOS.Web.Account;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

public class VerificationStandSessionTests
{
    private static readonly string Secret = new('k', VerificationStandSession.MinSecretLength);
    private const string Email = "vstand.host@vstand.flowos.ua";
    private static readonly DateTimeOffset Now = new(2026, 11, 10, 12, 0, 0, TimeSpan.Zero);

    private static long In(TimeSpan span) => (Now + span).ToUnixTimeSeconds();

    [Fact]
    public void Verify_AcceptsAFreshTokenForAStandAccount()
    {
        var exp = In(TimeSpan.FromMinutes(15));

        Assert.True(VerificationStandSession.Verify(Secret, Email, exp, VerificationStandSession.Sign(Secret, Email, exp), Now));
    }

    [Fact]
    public void Verify_RefusesAnExpiredToken()
    {
        var exp = In(TimeSpan.FromSeconds(-1));

        Assert.False(VerificationStandSession.Verify(Secret, Email, exp, VerificationStandSession.Sign(Secret, Email, exp), Now));
    }

    [Fact]
    public void Verify_RefusesATokenLivingLongerThanTheCap()
    {
        var exp = In(VerificationStandSession.MaxLifetime + TimeSpan.FromMinutes(1));

        Assert.False(VerificationStandSession.Verify(Secret, Email, exp, VerificationStandSession.Sign(Secret, Email, exp), Now));
    }

    [Fact]
    public void Verify_RefusesASignatureMadeForAnotherAccountOrExpiry()
    {
        var exp = In(TimeSpan.FromMinutes(15));
        var signature = VerificationStandSession.Sign(Secret, Email, exp);

        Assert.False(VerificationStandSession.Verify(Secret, "vstand.active@vstand.flowos.ua", exp, signature, Now));
        Assert.False(VerificationStandSession.Verify(Secret, Email, exp + 60, signature, Now));
    }

    [Fact]
    public void Verify_RefusesASignatureMadeWithAnotherSecret()
    {
        var exp = In(TimeSpan.FromMinutes(15));
        var signature = VerificationStandSession.Sign(new string('z', VerificationStandSession.MinSecretLength), Email, exp);

        Assert.False(VerificationStandSession.Verify(Secret, Email, exp, signature, Now));
    }

    // A leaked secret must reach seed data and nothing else: a real person's address is refused even with a
    // perfectly valid signature.
    [Theory]
    [InlineData("someone@gmail.com")]
    [InlineData("owner@flowos.in.ua")]
    [InlineData("vstand.host@vstand.flowos.ua.evil.com")]
    public void Verify_RefusesAnAddressThatIsNotASeededAccount(string email)
    {
        var exp = In(TimeSpan.FromMinutes(15));

        Assert.False(VerificationStandSession.Verify(Secret, email, exp, VerificationStandSession.Sign(Secret, email, exp), Now));
    }

    [Fact]
    public void Verify_RefusesAShortSecretEvenWhenTheSignatureMatches()
    {
        var shortSecret = new string('s', VerificationStandSession.MinSecretLength - 1);
        var exp = In(TimeSpan.FromMinutes(15));

        Assert.False(VerificationStandSession.Verify(shortSecret, Email, exp, VerificationStandSession.Sign(shortSecret, Email, exp), Now));
    }

    [Theory]
    [InlineData("stand.student@demo.flowos.ua")]
    [InlineData("VSTAND.HOST@VSTAND.FLOWOS.UA")]
    public void IsStandAccount_RecognisesTheSeededDomains(string email)
        => Assert.True(VerificationStandSession.IsStandAccount(email));
}
