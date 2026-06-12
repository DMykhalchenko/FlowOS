using FlowOS.Web.Localization;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

public sealed class CultureEndpointsTests
{
    [Theory]
    [InlineData("en", "en")]
    [InlineData("uk", "uk")]
    public void ResolveCulture_KeepsSupportedCulture(string input, string expected)
        => Assert.Equal(expected, CultureEndpoints.ResolveCulture(input));

    [Theory]
    [InlineData("fr")]      // unsupported
    [InlineData("en-US")]   // not in the neutral set
    [InlineData("")]
    [InlineData(null)]
    [InlineData("  ")]
    public void ResolveCulture_FallsBackToDefault_ForUnsupportedOrBlank(string? input)
        => Assert.Equal("en", CultureEndpoints.ResolveCulture(input));

    [Theory]
    [InlineData("/dashboard", "/dashboard")]
    [InlineData("/admin/crm?filter=active", "/admin/crm?filter=active")]   // query state preserved
    [InlineData("/s/acme/classes?x=1", "/s/acme/classes?x=1")]
    [InlineData("/", "/")]
    public void ResolveReturnUrl_KeepsLocalRelativePath(string input, string expected)
        => Assert.Equal(expected, CultureEndpoints.ResolveReturnUrl(input));

    [Theory]
    [InlineData("https://evil.example/x")]   // absolute
    [InlineData("//evil.example/x")]          // protocol-relative
    [InlineData("/\\evil.example")]           // backslash (IE/legacy protocol-relative)
    [InlineData("/bad\npath")]                // control-char / header injection
    [InlineData("dashboard")]                  // not rooted
    [InlineData("")]
    [InlineData(null)]
    public void ResolveReturnUrl_RejectsNonLocal_FallingBackToRoot(string? input)
        => Assert.Equal("/", CultureEndpoints.ResolveReturnUrl(input));
}
