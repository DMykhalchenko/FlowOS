using FlowOS.Web.Account;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

public sealed class AccountRegistrationTests
{
    [Theory]
    [InlineData("Jane Doe", "jane@example.com", "jane-doe")]
    [InlineData("  Jane   Doe  ", "jane@example.com", "jane-doe")]
    [InlineData("Café & Co!!", "x@example.com", "café-co")]
    public void BuildStudioSlug_Slugifies_Full_Name(string fullName, string email, string expected)
        => Assert.Equal(expected, AccountEndpoints.BuildStudioSlug(fullName, email));

    [Theory]
    [InlineData("", "jane.doe@example.com", "jane-doe")]
    [InlineData("   ", "owner@example.com", "owner")]
    public void BuildStudioSlug_Falls_Back_To_Email_Local_Part(string fullName, string email, string expected)
        => Assert.Equal(expected, AccountEndpoints.BuildStudioSlug(fullName, email));

    [Theory]
    [InlineData("", "")]
    [InlineData("   ", "  ")]
    [InlineData("!!!", "@@@")]
    public void BuildStudioSlug_Defaults_When_Nothing_Slugifiable(string fullName, string email)
        => Assert.Equal("studio", AccountEndpoints.BuildStudioSlug(fullName, email));

    [Theory]
    [InlineData("Jane Doe", "Jane Doe's Studio")]
    [InlineData("  Jane  ", "Jane's Studio")]
    public void BuildStudioName_Derives_Studio_From_Full_Name(string fullName, string expected)
        => Assert.Equal(expected, AccountEndpoints.BuildStudioName(fullName));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void BuildStudioName_Defaults_When_Full_Name_Blank(string fullName)
        => Assert.Equal("My Studio", AccountEndpoints.BuildStudioName(fullName));
}
