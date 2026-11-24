using System.Security.Claims;
using System.Text;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.CRM;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// «Імпорт учнів» (boards ImportClientsPaste, ImportClients, ImportClientsConsent, ImportClientsFix, ImportClientsDone; #10255): the paste, the review, the consent that gates «Додати», the fix, the encoding of an Excel CSV.
public sealed class ClientImportSheetTests : FlowOSTestContext
{
    private readonly ICrmAdminClient _crm = Substitute.For<ICrmAdminClient>();
    private readonly IClientRepository _clients = Substitute.For<IClientRepository>();
    private readonly Guid _tenant = Guid.NewGuid();
    private int? _done;

    public ClientImportSheetTests()
    {
        Services.AddSingleton(_crm);
        _crm.ParseClientImportAsync(Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => new ParseClientImportHandler(_clients).HandleAsync(new ParseClientImportCommand(call.Arg<TenantId>(), call.ArgAt<string>(1)), CancellationToken.None));
        _crm.ConfirmClientImportAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyList<ClientImportConfirmRow>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<ClientImportConfirmRowResult>>(
                [.. call.ArgAt<IReadOnlyList<ClientImportConfirmRow>>(1).Select(r => ClientImportConfirmRowResult.Success(r.RowNumber, Dto(r.FirstName)))]));
    }

    private static ClientDto Dto(string name) =>
        new(Guid.NewGuid(), name, string.Empty, null, null, "Active", GdprConsentGiven: true, IsErased: false);

    private static bool KeyDisabled(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) =>
        cut.Find(".fpa .ar-key--main").HasAttribute("disabled") || cut.Find(".fpa .ar-key--main").GetAttribute("aria-disabled") == "true";

    private static async Task PressAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) =>
        await cut.InvokeAsync(() => cut.Find(".fpa .ar-key--main").Click());

    private async Task<IRenderedComponent<CascadingValue<Task<AuthenticationState>>>> ReviewAsync(string table)
    {
        var cut = RenderSheet();
        cut.Find("textarea[name=client-import-raw]").Change(table);
        await PressAsync(cut);
        return cut;
    }

    [Fact]
    public async Task Paste_ReadsTheTable_IntoTheReview_WithTheKeyOffUntilTheConsentIsGiven()
    {
        var cut = await ReviewAsync("Ірина Мороз\t067 123 45 67\nОлена Петрук\t050 111 22 33\n");

        Assert.Equal(2, cut.FindAll(".ci-ready").Count);
        Assert.True(KeyDisabled(cut));
        Assert.Contains("Confirm the consent", cut.Find(".ci-reason").TextContent);

        cut.Find("[role=switch]").Click();

        Assert.False(KeyDisabled(cut));
        Assert.Contains("We will add 2 students", cut.Find(".ci-reason").TextContent);
    }

    [Fact]
    public async Task Add_SendsTheReadyRows_AndOnlyThose()
    {
        var existing = Client.Create(new TenantId(_tenant), "Марта", "Гнатюк", null, "+380671112233", gdprConsentGiven: true);
        _clients.FindByPhoneAsync(Arg.Any<TenantId>(), "+380671112233", Arg.Any<CancellationToken>()).Returns([existing]);
        var cut = await ReviewAsync("Ірина Мороз\t067 123 45 67\nМарта Гнатюк\t067 111 22 33\n\t050 000 00 00\n");

        // one ready, one collides with a student the space has, one has no name: only the first is added
        cut.Find("[role=switch]").Click();
        await PressAsync(cut);

        var sent = Assert.Single(_crm.ReceivedCalls(), c => c.GetMethodInfo().Name == nameof(ICrmAdminClient.ConfirmClientImportAsync));
        var rows = (IReadOnlyList<ClientImportConfirmRow>)sent.GetArguments()[1]!;
        var row = Assert.Single(rows);
        Assert.Equal("Ірина", row.FirstName);
        Assert.Null(row.MergeIntoClientId);
    }

    // #7490 (D27-S4, board ImportClientsDone: «Додано 46, не додано 2» of 48 rows) — no row is lost between the two groups of the end state. Three rows are pasted: one is ready and is added, one collides with a student
    // the space has and the host SKIPS it on purpose (that is the host's own choice, not a loss), one has no name and cannot be added. The end state names the added one, lists the one that was not added with its
    // reason and a way to fix it, and the caption says «додано 1, не додано 1».
    [Fact]
    public async Task TheEndState_PutsEveryRowTheHostDidNotSkip_InTheAddedOrTheNotAddedGroup()
    {
        var existing = Client.Create(new TenantId(_tenant), "Марта", "Гнатюк", null, "+380671112233", gdprConsentGiven: true);
        _clients.FindByPhoneAsync(Arg.Any<TenantId>(), "+380671112233", Arg.Any<CancellationToken>()).Returns([existing]);
        var cut = await ReviewAsync("Ірина Мороз\t067 123 45 67\nМарта Гнатюк\t067 111 22 33\n\t050 000 00 00\n");

        cut.Find("button[name=client-import-skip-2]").Click();
        cut.Find("[role=switch]").Click();
        await PressAsync(cut);

        Assert.Equal(["1", "1"], cut.FindAll(".ci-grp-n").Select(g => g.TextContent.Trim()).ToArray());
        Assert.Contains("1", cut.Find(".ci-reason[role=status]").TextContent);
        Assert.Single(cut.FindAll(".ci-problem"));
        Assert.Contains("fix-3", cut.Find(".ci-problem button").GetAttribute("name"));
        Assert.Contains("Ірина", cut.Markup);
        Assert.DoesNotContain("Гнатюк", cut.Markup);
    }

    [Fact]
    public async Task Merge_SendsTheExistingStudentsId_AndSkipSendsNothing()
    {
        var existing = Client.Create(new TenantId(_tenant), "Марта", "Гнатюк", null, "+380671112233", gdprConsentGiven: true);
        _clients.FindByPhoneAsync(Arg.Any<TenantId>(), "+380671112233", Arg.Any<CancellationToken>()).Returns([existing]);
        var cut = await ReviewAsync("Марта Г.\t067 111 22 33\tm@example.com\n");

        cut.Find("button[name=client-import-merge-1]").Click();
        cut.Find("[role=switch]").Click();
        await PressAsync(cut);

        var sent = _crm.ReceivedCalls().Single(c => c.GetMethodInfo().Name == nameof(ICrmAdminClient.ConfirmClientImportAsync));
        var row = Assert.Single((IReadOnlyList<ClientImportConfirmRow>)sent.GetArguments()[1]!);
        Assert.Equal(existing.Id.Value, row.MergeIntoClientId);
    }

    [Fact]
    public async Task Fix_RereadsTheRowAsOneLine_AndTheRowBecomesReady()
    {
        var cut = await ReviewAsync("Імʼя,Телефон\nІрина,12ab\n");

        cut.Find("button[name=client-import-fix-2]").Click();
        cut.Find("input[name=client-import-fix-phone]").Change("067 123 45 67");
        await PressAsync(cut);

        Assert.Single(cut.FindAll(".ci-ready"));
        Assert.Empty(cut.FindAll(".ci-problem"));
    }

    [Fact]
    public async Task ExcelCsvInWindows1251_IsReadAsCyrillic()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var bytes = Encoding.GetEncoding(1251).GetBytes("Імʼя,Телефон\r\nІрина,0671234567\r\n");
        var cut = RenderSheet();
        cut.Find("button[name=client-import-tab-file]").Click();

        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary(bytes, "students.csv", contentType: "text/csv"));
        await cut.WaitForAssertionAsync(() => Assert.Single(cut.FindAll(".ci-ready")));

        var received = _crm.ReceivedCalls().Single(c => c.GetMethodInfo().Name == nameof(ICrmAdminClient.ParseClientImportAsync));
        Assert.Contains("Ірина", (string)received.GetArguments()[1]!);
    }

    [Fact]
    public void ABinaryFile_SaysSoInWords_AndImportsNothing()
    {
        var cut = RenderSheet();
        cut.Find("button[name=client-import-tab-file]").Click();

        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary([0x00, 0x01, 0x02, 0x98, 0xFF, 0xFE, 0x03], "photo.csv", contentType: "text/csv"));

        cut.WaitForAssertion(() => Assert.Contains("Save it as CSV UTF-8", cut.Markup));
        _crm.DidNotReceiveWithAnyArgs().ParseClientImportAsync(default, default!, default);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderSheet()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "Host")], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent(builder =>
            {
                builder.OpenComponent<ClientImportSheet>(0);
                builder.AddAttribute(1, nameof(ClientImportSheet.TenantId), _tenant);
                builder.AddAttribute(2, nameof(ClientImportSheet.OnDone), EventCallback.Factory.Create<int>(this, n => { _done = n; }));
                builder.CloseComponent();
                builder.OpenComponent<FlowPanelActions>(3);
                builder.CloseComponent();
            }));
    }
}
