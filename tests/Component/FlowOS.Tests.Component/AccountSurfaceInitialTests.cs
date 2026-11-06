using FlowOS.Web.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// #9566 — the letter on the avatar: the name's first letter, else the e-mail's, «?» only when there is neither (boards TabletMenuMeNoName, MeStudent).
public sealed class AccountSurfaceInitialTests
{
    [Theory]
    [InlineData("Олена Коваль", "olena@example.com", "О")]
    [InlineData("  марія", "maria@example.com", "М")]
    [InlineData(null, "olena@example.com", "O")]
    [InlineData("", "dev-owner@flowos.local", "D")]
    [InlineData("   ", "dev-owner@flowos.local", "D")]
    [InlineData(null, "+380501234567", "?")]
    [InlineData(null, null, "?")]
    public void TheLetter_IsTheNamesFirst_ElseTheEmails_ElseAQuestionMark(string? name, string? email, string expected) =>
        Assert.Equal(expected, AccountSurface.InitialOf(name, email));

    // The sign-in name of an account is its phone, which starts with «+»: a symbol is skipped, the first LETTER wins.
    [Fact]
    public void ASymbolInFront_IsSkipped() =>
        Assert.Equal("Д", AccountSurface.InitialOf("+ Данило", null));
}
