using FlowOS.Web.Account;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

public sealed class AccountRedirectTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void SanitizeReturnUrl_Defaults_To_Feed_Home_When_No_ReturnUrl(string? returnUrl)
        => Assert.Equal("/me/feed", AccountEndpoints.SanitizeReturnUrl(returnUrl));

    [Theory]
    [InlineData("/admin/crm")]
    [InlineData("/calendar")]
    [InlineData("/admin/schedule?day=mon")]
    [InlineData("/s/demo/%D1%88%D1%83%D0%BA%D0%B0%D1%8E?what=yoga&send=1")]
    public void SanitizeReturnUrl_Preserves_App_Local_Relative_Url(string returnUrl)
        => Assert.Equal(returnUrl, AccountEndpoints.SanitizeReturnUrl(returnUrl));

    [Theory]
    [InlineData("https://evil.example/steal")]
    [InlineData("http://evil.example")]
    [InlineData("//evil.example")]
    [InlineData("/\\evil.example")]
    [InlineData("admin/crm")]
    [InlineData("javascript:alert(1)")]
    [InlineData("/s/demo/%D1%")]
    [InlineData("/s/demo/%%D1%2F%88")]
    [InlineData("/s/demo/шукаю")]
    public void SanitizeReturnUrl_Rejects_Off_Site_Or_Non_Rooted_Url(string returnUrl)
        => Assert.Equal("/me/feed", AccountEndpoints.SanitizeReturnUrl(returnUrl));
}
