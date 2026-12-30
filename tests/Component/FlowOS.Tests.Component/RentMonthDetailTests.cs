// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Leasing;
using FlowOS.Web.Localization;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Xunit;

namespace FlowOS.Tests.Component;

// #13165 (boards RentMonth, RentMonthEmpty) — the sheet «Оренда за місяць»: the words of the rows, the step between months, the file.
public sealed class RentMonthDetailTests : FlowOSTestContext
{
    private static readonly Guid Space = Guid.NewGuid();
    private readonly FakeMonths _months = new();

    private static readonly RentMonthDto October = new("Простір Дихання", 2026, 10, true,
    [
        new RentMonthHall("Світлий", TimeSpan.FromHours(9), 280_000, 70_000, 6, 62, 0),
        new RentMonthHall("Камерний", TimeSpan.FromHours(3.5), 110_000, 32_500, 3, 14, 1),
        new RentMonthHall("Малий", TimeSpan.FromHours(1), 40_000, 0, 1, 0, 1),
    ]);

    private IRenderedComponent<RentMonthDetail> Open(int month = 10)
    {
        Services.AddScoped<IRentMonthClient>(_ => _months);
        return Render<RentMonthDetail>(p => p.Add(c => c.LandlordTenantId, Space).Add(c => c.Year, 2026).Add(c => c.Month, month));
    }

    private DockKey? CsvKey() => Services.GetRequiredService<ShellDockState>().Current!.Keys!.SingleOrDefault(k => k.IconName == "download");

    private static string Plain(string text) => text.Replace('\u00A0', ' ').Replace('\u202F', ' ').Trim();

    [Fact]
    public void TheMonth_ReadsAsTheBoard()
    {
        using var culture = UiCultureScope.Use("uk");
        _months.Answers[(2026, 10)] = October;

        var cut = Open();

        Assert.Equal("Простір Дихання", cut.Find(".rmd-space").TextContent);
        Assert.Equal("Жовтень 2026", cut.Find("[data-testid=rent-month-name]").TextContent);
        Assert.Equal("5 325 ₴", Plain(cut.Find("[data-testid=rent-month-sum]").TextContent));
        Assert.Equal("отримано 4 300 ₴ · чекає 1 025 ₴", Plain(cut.Find("[data-testid=rent-month-split]").TextContent));
        Assert.Equal(["Світлий", "Камерний", "Малий"], cut.FindAll(".rmd-name").Select(e => e.TextContent));
        var facts = cut.FindAll(".rmd-facts").Select(e => Plain(e.TextContent)).ToList();
        Assert.Equal("9 год · 6 занять · 62 людини", facts[0]);
        Assert.EndsWith("3 заняття · 14 людей, на одному менше 3", facts[1], StringComparison.Ordinal);
        Assert.Equal("1 год · 1 заняття · менше 3 людей", facts[2]);
        Assert.True(cut.Find("[aria-label='Наступний місяць']").HasAttribute("disabled"));
        Assert.Equal("Завантажити CSV", CsvKey()!.Label);
        Assert.Equal((new TenantId(Space), 2026, 10), Assert.Single(_months.Asked));
    }

    [Fact]
    public void AnEmptyMonth_SaysSo_AndOffersNoFile()
    {
        using var culture = UiCultureScope.Use("uk");
        _months.Answers[(2026, 10)] = October;
        _months.Answers[(2026, 9)] = new RentMonthDto("Простір Дихання", 2026, 9, false, []);
        var cut = Open();

        cut.Find("[aria-label='Попередній місяць']").Click();

        Assert.Equal("У вересні зали не орендували.", cut.Find("[data-testid=rent-month-empty]").TextContent);
        Assert.Null(CsvKey());
        Assert.False(cut.Find("[aria-label='Наступний місяць']").HasAttribute("disabled"));

        cut.Find("[aria-label='Наступний місяць']").Click();

        Assert.Equal(3, cut.FindAll("[data-testid=rent-month-hall]").Count);
        Assert.NotNull(CsvKey());
    }

    [Fact]
    public void AFailedRead_OffersToTryAgain()
    {
        using var culture = UiCultureScope.Use("uk");
        var cut = Open();
        Assert.Null(CsvKey());

        _months.Answers[(2026, 10)] = October;
        cut.Find(".fer-retry").Click();

        Assert.Equal(3, cut.FindAll("[data-testid=rent-month-hall]").Count);
    }

    [Fact]
    public async Task ALateAnswer_OfTheMonthLeft_DoesNotReplaceTheOneOnScreen()
    {
        using var culture = UiCultureScope.Use("uk");
        var slow = new TaskCompletionSource<RentMonthDto>();
        _months.Answers[(2026, 10)] = October;
        _months.Slow[(2026, 9)] = slow;
        _months.Answers[(2026, 8)] = new RentMonthDto("Простір Дихання", 2026, 8, false, []);
        var cut = Open();

        cut.Find("[aria-label='Попередній місяць']").Click();
        cut.Find("[aria-label='Попередній місяць']").Click();
        await cut.InvokeAsync(() => slow.SetResult(October with { Month = 9, IsCurrent = false }));

        Assert.Equal("Серпень 2026", cut.Find("[data-testid=rent-month-name]").TextContent);
        Assert.Equal("У серпні зали не орендували.", cut.Find("[data-testid=rent-month-empty]").TextContent);
    }

    [Fact]
    public async Task TheKey_SavesTheRowsOfTheScreen()
    {
        using var culture = UiCultureScope.Use("uk");
        _months.Answers[(2026, 10)] = October;
        var module = JSInterop.SetupModule($"./js/file-download.js?v={AssetVersion.Current}");
        module.SetupVoid("downloadText", _ => true).SetVoidResult();
        var cut = Open();

        await cut.InvokeAsync(() => CsvKey()!.OnClick.InvokeAsync());

        var call = Assert.Single(module.Invocations["downloadText"]);
        Assert.Equal("rent-2026-10.csv", call.Arguments[0]);
        Assert.Equal("text/csv", call.Arguments[1]);
        Assert.Equal(RentMonthCsv.Build(October, Services.GetRequiredService<IStringLocalizer<AdminResource>>()), call.Arguments[2]);
        Assert.Empty(cut.FindAll("[role=alert]"));
    }

    [Theory]
    [InlineData("uk-UA", ";", "3,5", "1425")]
    [InlineData("en-US", ",", "3.5", "1425")]
    public void TheFile_HasARowPerHall_AndTheTotal_InTheReadersNumbers(string culture, string separator, string hours, string sum)
    {
        using var ui = UiCultureScope.Use(culture);
        var before = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo(culture);
        try
        {
            var csv = RentMonthCsv.Build(October, Services.GetRequiredService<IStringLocalizer<AdminResource>>());

            var lines = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(5, lines.Length);
            Assert.Equal(["Камерний", hours, sum, "1100", "325", "3", "14", "1"], lines[2].Split(separator));
            Assert.Equal(["5325", "4300", "1025", "10", "76", "2"], lines[4].Split(separator)[2..]);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void AHallNamedLikeAFormula_OrWithTheSeparator_StaysText()
    {
        using var culture = UiCultureScope.Use("uk");
        var month = new RentMonthDto("П", 2026, 10, true,
            [new RentMonthHall("=HYPERLINK(\"x\")", TimeSpan.Zero, 0, 100, 0, 0, 0), new RentMonthHall("Зал; 2, північ", TimeSpan.Zero, 0, 100, 0, 0, 0)]);

        var csv = RentMonthCsv.Build(month, Services.GetRequiredService<IStringLocalizer<AdminResource>>());

        Assert.Contains("\"'=HYPERLINK(\"\"x\"\")\"", csv);
        Assert.Contains("\"Зал; 2, північ\"", csv);
    }

    private sealed class FakeMonths : IRentMonthClient
    {
        public Dictionary<(int, int), RentMonthDto> Answers { get; } = [];
        public Dictionary<(int, int), TaskCompletionSource<RentMonthDto>> Slow { get; } = [];
        public List<(TenantId, int, int)> Asked { get; } = [];

        public Task<RentMonthDto> GetAsync(TenantId landlordTenantId, int? year, int? month, CancellationToken cancellationToken)
        {
            var key = (year!.Value, month!.Value);
            Asked.Add((landlordTenantId, key.Item1, key.Item2));
            if (Slow.TryGetValue(key, out var slow))
                return slow.Task;
            return Answers.TryGetValue(key, out var answer) ? Task.FromResult(answer) : Task.FromException<RentMonthDto>(new TimeoutException("down"));
        }
    }
}
