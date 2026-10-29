using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Localization;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

public sealed class ValidationMessageLocalizationTests
{
    [Theory]
    [InlineData("en", "First name is required.")]
    [InlineData("uk", "Вкажіть ім’я.")]
    public void ValidationMessages_ResolvePerCulture(string culture, string expected)
        => WithCulture(culture, () => Assert.Equal(expected, ValidationMessages.FirstNameRequired));

    // Proves the actual data-annotations wiring used on the form models localizes: the validator
    // resolves ErrorMessageResourceType+Name through the ResourceManager honouring CurrentUICulture.
    [Theory]
    [InlineData("en", "First name is required.")]
    [InlineData("uk", "Вкажіть ім’я.")]
    public void RequiredAttribute_WithResource_FormatsLocalizedMessage(string culture, string expected)
    {
        var attribute = new RequiredAttribute
        {
            ErrorMessageResourceType = typeof(ValidationMessages),
            ErrorMessageResourceName = nameof(ValidationMessages.FirstNameRequired),
        };

        WithCulture(culture, () => Assert.Equal(expected, attribute.FormatErrorMessage("FirstName")));
    }

    // #9037 — a name past 120 characters used to surface the framework's English "The field DisplayName must be a string or array type…" on the hall and instructor forms.
    [Theory]
    [InlineData(typeof(CreateHallPage), "CreateHallModel", "Name", "en", "Name must be 120 characters or fewer.")]
    [InlineData(typeof(CreateHallPage), "CreateHallModel", "Name", "uk", "Назва має містити не більше ніж 120 символів.")]
    [InlineData(typeof(CreateStudioInstructorPage), "CreateInstructorModel", "DisplayName", "en", "Name must be 120 characters or fewer.")]
    [InlineData(typeof(CreateStudioInstructorPage), "CreateInstructorModel", "DisplayName", "uk", "Ім’я має містити не більше ніж 120 символів.")]
    public void NameForms_TooLongName_ReadsInTheUiLanguage_NotTheFrameworkEnglish(Type page, string model, string property, string culture, string expected)
    {
        var member = page.GetNestedType(model, BindingFlags.NonPublic)!.GetProperty(property)!;
        var attribute = member.GetCustomAttribute<MaxLengthAttribute>()!;

        WithCulture(culture, () =>
        {
            Assert.Equal(expected, attribute.FormatErrorMessage(property));
            Assert.Equal(ValidationResult.Success, attribute.GetValidationResult(new string('Я', 120), new ValidationContext(new object())));
            Assert.Equal(expected, attribute.GetValidationResult(new string('Я', 121), new ValidationContext(new object()))!.ErrorMessage);
        });
    }

    [Theory]
    [InlineData("en", "Enter a name.")]
    [InlineData("uk", "Вкажіть ім’я.")]
    public void InstructorForm_EmptyName_AsksForAName_NotATitle(string culture, string expected)
    {
        var attribute = typeof(CreateStudioInstructorPage).GetNestedType("CreateInstructorModel", BindingFlags.NonPublic)!
            .GetProperty("DisplayName")!.GetCustomAttribute<RequiredAttribute>()!;

        WithCulture(culture, () => Assert.Equal(expected, attribute.FormatErrorMessage("DisplayName")));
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
