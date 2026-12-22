using System.Globalization;
using System.Xml.Linq;
using Bunit;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.CRM;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Radzen;
using Xunit;

namespace FlowOS.Tests.Component;

// net11 epic 2, Л1 (#11851): the inline create form of FlowClientPicker answers in the language of the
// request, and the two ValidationMessages resources stay a pair. A key missing from the Ukrainian file
// falls back to the English text without an error, so the pairing is the only thing that notices it.
public sealed class ClientPickerValidationLocalizationTests : FlowOSTestContext
{
    private const string ResourceDirectory = "src/Web/FlowOS.Web.UI/Resources/Localization";

    public ClientPickerValidationLocalizationTests()
    {
        Services.AddRadzenComponents();
        var crm = Substitute.For<ICrmAdminClient>();
        crm.SearchClientsAsync(default, default, default, default, default).ReturnsForAnyArgs(
            Task.FromResult(new PagedResult<ClientDto>([], 0, 1, 10)));
        Services.AddSingleton(crm);
    }

    [Fact]
    public void EveryKeyOfTheNeutralResourceHasAUkrainianPairAndBackwards()
    {
        var neutral = Keys("ValidationMessages.resx");
        var ukrainian = Keys("ValidationMessages.uk.resx");

        Assert.Empty(neutral.Except(ukrainian));
        Assert.Empty(ukrainian.Except(neutral));
    }

    [Fact]
    public void TheKeysTheFormReadsAreInBothFiles()
    {
        var expected = new[] { "FirstNameRequired", "LastNameRequired", "EmailInvalid" };

        Assert.Empty(expected.Except(Keys("ValidationMessages.resx")));
        Assert.Empty(expected.Except(Keys("ValidationMessages.uk.resx")));
    }

    [Theory]
    [InlineData("uk", "Вкажіть ім’я.", "Вкажіть прізвище.", "Схоже, в email помилка. Перевірте його.")]
    [InlineData("en", "First name is required.", "Last name is required.", "Enter a valid email address.")]
    public async Task EmptyAndWrongFields_AreAnsweredInTheCultureOfTheRequest(
        string culture, string firstName, string lastName, string email)
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            var cut = Render<FlowClientPicker>(p => p
                .Add(x => x.TenantId, new TenantId(Guid.NewGuid()))
                .Add(x => x.Label, "Client")
                .Add(x => x.AllowCreate, true));
            cut.Find("button.flow-button-secondary").Click();
            cut.WaitForAssertion(() => cut.Find(".fcp-create-trigger").Click());
            cut.Find("input[name=client-picker-create-email]").Change("not-an-email");

            await cut.InvokeAsync(() => cut.Find("form").Submit());

            Assert.Contains(firstName, cut.Markup);
            Assert.Contains(lastName, cut.Markup);
            Assert.Contains(email, cut.Markup);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    private static HashSet<string> Keys(string file) =>
        XDocument.Load(Path.Combine(FindRepoRoot(), ResourceDirectory, file))
            .Root!.Elements("data")
            .Select(e => (string)e.Attribute("name")!)
            .ToHashSet(StringComparer.Ordinal);

    private static string FindRepoRoot()
    {
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;

            current = Path.GetDirectoryName(current);
        }

        throw new InvalidOperationException("FlowOS.sln was not found above the test binaries.");
    }
}
