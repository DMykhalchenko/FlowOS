// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Web.ClassCatalogue;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using CataloguePage = FlowOS.Web.Components.Pages.Public.ClassCataloguePage;

namespace FlowOS.Tests.Component;

// #9976 layer 4f, baseline §4.7 — a catalogue page with bookings on its classes names no booker: the models it is built from carry nothing about a student, the rendered page has no e-mail or phone, and the
// only figure derived from students is the count of free seats.
public sealed class ClassCatalogueNoStudentDataTests : FlowOSTestContext
{
    private static readonly Regex Student = new("booker|student|client|attendee|guest|participant|phone|e-?mail|payer|buyer", RegexOptions.IgnoreCase);

    [Theory]
    [InlineData(typeof(ClassCatalogueRow))]
    [InlineData(typeof(ClassCataloguePlaced))]
    [InlineData(typeof(ClassCataloguePageContent))]
    [InlineData(typeof(ClassCataloguePlacement))]
    public void TheModelsAPageIsBuiltFrom_CarryNothingAboutAStudent(Type model)
    {
        var members = model.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name).Where(n => Student.IsMatch(n)).ToList();

        Assert.Empty(members);
        Assert.Contains(model.GetProperties(), p => p.Name is "FreeSeats" or "Rows" or "Classes" or "Slot" or "Supply" or "Title");   // the control: the scan reads real members
    }

    [Fact]
    public void ARenderedPageWithBookedClasses_HasNoEmailAndNoPhone_OnlyTheFreeSeats()
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo("uk");
        try
        {
            var target = new ClassCatalogueTarget("kyiv", "yoga");
            Services.AddSingleton<ICityReference>(JsonCityReference.FromJson("""{ "version": "v1", "cities": [ { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [] } ] }"""));
            Services.AddSingleton<IClassCatalogueClient>(new Client(target));
            Services.AddSingleton<IClassCatalogueResolver>(new Resolver(target));

            var cut = Render<CataloguePage>(p => p.Add(c => c.City, "kyiv").Add(c => c.Group, "yoga"));

            Assert.Contains("1 місце", cut.Markup, StringComparison.Ordinal);   // the control: the one derived figure is on the page
            Assert.DoesNotMatch(@"[\w.+-]+@[\w-]+\.[\w.]+", cut.Markup);
            // A phone number as people write one (+380…, or a national 0XX XXX XX XX) — not any long run of digits: the markup carries GUIDs, whose digits are not a phone.
            Assert.DoesNotMatch(@"\+380[\d\s()-]{9,}|(?<![\w-])0\d{2}[\s-]?\d{3}[\s-]?\d{2}[\s-]?\d{2}(?![\w-])", cut.Markup.Replace("&#160;", " "));
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    private sealed class Client(ClassCatalogueTarget target) : IClassCatalogueClient
    {
        public Task<IReadOnlyList<ClassCataloguePlaced>> GetPlacedAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ClassCataloguePlaced>>([]);

        public Task<ClassCatalogueSupply> GetSupplyAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new ClassCatalogueSupply(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, [], 0, 0, new Dictionary<string, int>(), []));

        public Task<ClassCataloguePageContent> GetPageAsync(ClassCatalogueTarget t, CancellationToken cancellationToken)
        {
            var start = new DateTimeOffset(2026, 11, 11, 10, 0, 0, TimeSpan.Zero);
            var row = new ClassCatalogueRow(Guid.NewGuid(), start, start.AddHours(1), "Віньяса", "yoga", "Марія", "prostir", "Простір", "вул. Хорива, 3", 30_000, false, "Vinyasa", FreeSeats: 1);
            return Task.FromResult(new ClassCataloguePageContent(target, [row], 1, 1, 30_000));
        }
    }

    private sealed class Resolver(ClassCatalogueTarget target) : IClassCatalogueResolver
    {
        public Task<ClassCatalogueResolution> ResolveAsync(ClassCatalogueTarget t, CancellationToken cancellationToken) =>
            Task.FromResult(new ClassCatalogueResolution(target, ClassCataloguePageState.Indexable, 12, 4));

        public Task<IReadOnlyList<ClassCatalogueResolution>> ResolveAllAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ClassCatalogueResolution>>([new ClassCatalogueResolution(target, ClassCataloguePageState.Indexable, 12, 4)]);
    }
}
