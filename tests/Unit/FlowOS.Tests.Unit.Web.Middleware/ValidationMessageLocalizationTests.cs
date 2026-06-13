using System.ComponentModel.DataAnnotations;
using System.Globalization;
using FlowOS.Web.Localization;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

public sealed class ValidationMessageLocalizationTests
{
    [Theory]
    [InlineData("en", "First name is required.")]
    [InlineData("uk", "Вкажіть ім'я.")]
    public void ValidationMessages_ResolvePerCulture(string culture, string expected)
        => WithCulture(culture, () => Assert.Equal(expected, ValidationMessages.FirstNameRequired));

    // Proves the actual data-annotations wiring used on the form models localizes: the validator
    // resolves ErrorMessageResourceType+Name through the ResourceManager honouring CurrentUICulture.
    [Theory]
    [InlineData("en", "First name is required.")]
    [InlineData("uk", "Вкажіть ім'я.")]
    public void RequiredAttribute_WithResource_FormatsLocalizedMessage(string culture, string expected)
    {
        var attribute = new RequiredAttribute
        {
            ErrorMessageResourceType = typeof(ValidationMessages),
            ErrorMessageResourceName = nameof(ValidationMessages.FirstNameRequired),
        };

        WithCulture(culture, () => Assert.Equal(expected, attribute.FormatErrorMessage("FirstName")));
    }

    private static void WithCulture(string culture, Action assert)
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            assert();
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }
}
