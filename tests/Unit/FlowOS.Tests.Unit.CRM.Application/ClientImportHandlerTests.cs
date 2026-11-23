using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.CRM.Application;

public sealed class ClientImportHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();

    private static async Task<ClientImportResult> Parse(string input, FakeClientRepository? clients = null) =>
        await new ParseClientImportHandler(clients ?? new FakeClientRepository())
            .HandleAsync(new ParseClientImportCommand(Tenant, input), CancellationToken.None);

    // ── a table with no header, read by the shape of its cells ───────────────────────────────

    [Fact]
    public async Task PastedTable_WithoutHeader_IsReadByTheShapeOfItsCells()
    {
        var result = await Parse("Ірина Мороз\t067 123 45 67\tira@example.com\nОлена Петрук\t+380501112233\n");

        Assert.Equal(ClientImportSource.Table, result.Source);
        var first = result.Rows[0].Draft!;
        Assert.Equal(("Ірина", "Мороз", "+380671234567", "ira@example.com"), (first.FirstName, first.LastName, first.Phone, first.Email));
        var second = result.Rows[1].Draft!;
        Assert.Equal(("Олена", "Петрук", "+380501112233", (string?)null), (second.FirstName, second.LastName, second.Phone, second.Email));
        Assert.Equal(2, result.ReadyCount);
    }

    [Fact]
    public async Task ColumnOrderDoesNotMatter_WhenThereIsNoHeader()
    {
        var result = await Parse("0671234567,Тарас,Савчук\n");

        var draft = Assert.Single(result.Rows).Draft!;
        Assert.Equal(("Тарас", "Савчук", "+380671234567"), (draft.FirstName, draft.LastName, draft.Phone));
    }

    [Fact]
    public async Task SingleWordName_IsAFirstName()
    {
        var draft = Assert.Single((await Parse("Марія,0671234567")).Rows).Draft!;

        Assert.Equal(("Марія", string.Empty), (draft.FirstName, draft.LastName));
    }

    // ── a CSV with a header the host wrote ────────────────────────────────────────────────────

    [Fact]
    public async Task CsvWithUkrainianHeader_ReadsColumnsByName_AndSkipsTheHeader()
    {
        var result = await Parse("Ім'я,Прізвище,Телефон,Email\nІрина,Мороз,067 123 45 67,ira@example.com\n");

        Assert.True(result.Rows[0].IsSkippedHeader);
        var draft = result.Rows[1].Draft!;
        Assert.Equal(("Ірина", "Мороз", "+380671234567", "ira@example.com"), (draft.FirstName, draft.LastName, draft.Phone, draft.Email));
        Assert.Equal(ClientImportSource.Table, result.Source);
    }

    [Fact]
    public async Task SemicolonCsv_WithAQuotedCellHoldingTheDelimiter_IsNotCutInTwo()
    {
        var result = await Parse("Name;Phone\n\"Мороз; Ірина\";0671234567\n");

        var draft = Assert.Single(result.Rows, r => r.Draft is not null).Draft!;
        Assert.Equal("Мороз;", draft.FirstName);
        Assert.Equal("Ірина", draft.LastName);
    }

    // ── Google Contacts ───────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task GoogleContactsCsv_NewLayout_IsRecognisedByItsColumns()
    {
        const string csv =
            "﻿First Name,Middle Name,Last Name,Phonetic First Name,File As,E-mail 1 - Label,E-mail 1 - Value,Phone 1 - Label,Phone 1 - Value\r\n" +
            "Ірина,,Мороз,,,Home,ira@example.com,Mobile,+380 67 123 45 67\r\n" +
            "Олена,,\"Петрук, мол.\",,,,,Mobile,050 111 22 33 ::: 067 000 00 00\r\n";

        var result = await Parse(csv);

        Assert.Equal(ClientImportSource.GoogleContacts, result.Source);
        Assert.True(result.Rows[0].IsSkippedHeader);
        var first = result.Rows[1].Draft!;
        Assert.Equal(("Ірина", "Мороз", "+380671234567", "ira@example.com"), (first.FirstName, first.LastName, first.Phone, first.Email));
        var second = result.Rows[2].Draft!;
        Assert.Equal("Петрук, мол.", second.LastName);
        Assert.Equal("+380501112233", second.Phone);
    }

    [Fact]
    public async Task GoogleContactsCsv_OldLayout_UsesGivenAndFamilyName()
    {
        const string csv =
            "Name,Given Name,Additional Name,Family Name,E-mail 1 - Type,E-mail 1 - Value,Phone 1 - Type,Phone 1 - Value\n" +
            "Тарас Савчук,Тарас,,Савчук,* ,taras@example.com,Mobile,050 987 65 43\n";

        var result = await Parse(csv);

        Assert.Equal(ClientImportSource.GoogleContacts, result.Source);
        var draft = result.Rows[1].Draft!;
        Assert.Equal(("Тарас", "Савчук", "+380509876543", "taras@example.com"), (draft.FirstName, draft.LastName, draft.Phone, draft.Email));
    }

    [Fact]
    public async Task GoogleContactsPhoneLabelColumn_IsNotReadAsANumber()
    {
        var result = await Parse("First Name,Last Name,Phone 1 - Label,Phone 1 - Value,E-mail 1 - Value\nІрина,Мороз,Mobile,0671234567,\n");

        Assert.Equal("+380671234567", result.Rows[1].Draft!.Phone);
    }

    // ── what is shown to the host instead of being dropped ───────────────────────────────────

    [Fact]
    public async Task RowWithoutAName_IsAVisibleFailure()
    {
        var result = await Parse("Ім'я,Телефон\n,0671234567\n");

        Assert.Equal(DomainErrorCodes.Crm.ClientNameRequired, result.Rows[1].ParseError);
        Assert.Equal(1, result.FailedCount);
    }

    [Fact]
    public async Task UnreadablePhoneOrEmail_IsAVisibleFailure()
    {
        var result = await Parse("Ім'я,Телефон,Email\nІрина,12ab,\nОлена,0671234567,not-an-email\n");

        Assert.Equal(DomainErrorCodes.Crm.ClientPhoneInvalid, result.Rows[1].ParseError);
        Assert.Equal(DomainErrorCodes.Crm.ClientEmailInvalid, result.Rows[2].ParseError);
        // what was read survives the failure, so the review names the person and the fix form opens filled in
        Assert.Equal(("Ірина", "12ab"), (result.Rows[1].Draft!.FirstName, result.Rows[1].Draft!.Phone));
        Assert.Equal("not-an-email", result.Rows[2].Draft!.Email);
        Assert.False(result.Rows[1].IsReady);
    }

    [Fact]
    public async Task RowWithANameButNeitherPhoneNorEmail_IsReady_AsAStudentWithoutContact()
    {
        var result = await Parse("Ірина Мороз\n");

        var row = Assert.Single(result.Rows);
        Assert.True(row.IsReady);
        Assert.Null(row.Draft!.Phone);
        Assert.Null(row.Draft.Email);
        Assert.Equal(0, result.ProblemCount);
        Assert.Equal(1, result.ReadyCount);
    }

    [Fact]
    public async Task PhoneAlreadyInTheSpace_IsAProblemThatNamesTheExistingStudent()
    {
        var clients = new FakeClientRepository();
        var existing = Client.Create(Tenant, "Ірина", "Мороз", null, "+380671234567", gdprConsentGiven: true);
        await clients.AddAsync(existing, CancellationToken.None);

        var row = Assert.Single((await Parse("Ірина Мороз,067 123 45 67", clients)).Rows);

        Assert.Equal(DomainErrorCodes.Crm.ImportPhoneExists, row.Problem);
        Assert.Equal(existing.Id.Value, row.ExistingClientId);
    }

    [Fact]
    public async Task EmailAlreadyInTheSpace_IsAProblemThatNamesTheExistingStudent()
    {
        var clients = new FakeClientRepository();
        var existing = Client.Create(Tenant, "Ірина", "Мороз", "ira@example.com", null, gdprConsentGiven: true);
        await clients.AddAsync(existing, CancellationToken.None);

        var row = Assert.Single((await Parse("Ірина Мороз,ira@example.com", clients)).Rows);

        Assert.Equal(DomainErrorCodes.Crm.ImportEmailExists, row.Problem);
        Assert.Equal(existing.Id.Value, row.ExistingClientId);
    }

    [Fact]
    public async Task SamePhoneTwiceInTheFile_IsFoldedIntoTheFirstRow_WhichTakesTheFieldItLacked()
    {
        var result = await Parse("Ірина Мороз,0671234567\nІрина М.,+38 067 123 45 67,ira@example.com\n");

        Assert.True(result.Rows[0].IsReady);
        Assert.Equal("ira@example.com", result.Rows[0].Draft!.Email);
        Assert.Equal(1, result.Rows[1].MergedIntoRow);
        Assert.False(result.Rows[1].IsReady);
        Assert.Equal(1, result.ReadyCount);
        Assert.Equal(1, result.MergedCount);
        Assert.Equal(0, result.ProblemCount);
    }

    [Fact]
    public async Task SameEmailTwiceInTheFile_IgnoresCase_AndFoldsTheSecondRow()
    {
        var result = await Parse("Ірина,ira@example.com\nОлена,IRA@Example.com,0501112233\n");

        Assert.Equal(1, result.Rows[1].MergedIntoRow);
        Assert.Equal("+380501112233", result.Rows[0].Draft!.Phone);
    }

    [Fact]
    public async Task MoreThanFiveHundredRows_ReadsTheFirstFiveHundred_AndEndsWithOneVisibleRow()
    {
        var lines = string.Join('\n', Enumerable.Range(1, ParseClientImportHandler.MaxRows + 20).Select(i => $"Учень{i} Тест,050{i:0000000}"));

        var result = await Parse(lines);

        Assert.Equal(ParseClientImportHandler.MaxRows, result.ReadyCount);
        Assert.Equal(ParseClientImportHandler.MaxRows + 1, result.Rows.Count);
        Assert.Equal(DomainErrorCodes.Crm.ImportTooManyRows, result.Rows[^1].ParseError);
    }

    [Fact]
    public async Task EmptyInput_IsNoRows()
    {
        Assert.Empty((await Parse("  \n\n")).Rows);
    }

    // ── confirm ───────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Confirm_CreatesEachAcceptedRow_WithTheImportOrigin()
    {
        var clients = new FakeClientRepository();
        var handler = new ConfirmClientImportHandler(new CreateClientHandler(clients), clients);

        var results = await handler.HandleAsync(
            new ConfirmClientImportCommand(Tenant, [
                new ClientImportConfirmRow(2, "Ірина", "Мороз", "ira@example.com", "+380671234567"),
                new ClientImportConfirmRow(3, "Марія", string.Empty, null, "+380501112233")]),
            CancellationToken.None);

        Assert.All(results, r => Assert.NotNull(r.Created));
        Assert.All(results, r => Assert.Equal(nameof(ClientOrigin.Import), r.Created!.Origin));
        Assert.Equal([2, 3], results.Select(r => r.RowNumber).ToArray());
    }

    [Fact]
    public async Task Confirm_OneBadRow_DoesNotBlockTheOthers_AndIsReportedAgainstItsRowNumber()
    {
        var handler = new ConfirmClientImportHandler(new CreateClientHandler(new FakeClientRepository()), new FakeClientRepository());

        var results = await handler.HandleAsync(
            new ConfirmClientImportCommand(Tenant, [
                new ClientImportConfirmRow(2, "Ірина", "Мороз", null, "12ab"),
                new ClientImportConfirmRow(3, "Олена", "Петрук", null, "+380501112233")]),
            CancellationToken.None);

        Assert.Equal(DomainErrorCodes.Crm.ClientPhoneInvalid, results[0].Error);
        Assert.NotNull(results[1].Created);
    }

    [Fact]
    public async Task Confirm_Merge_FillsOnlyTheEmptyFieldsOfTheExistingStudent_AndCreatesNobody()
    {
        var clients = new FakeClientRepository();
        var existing = Client.Create(Tenant, "Ірина", "Мороз", "old@example.com", null, gdprConsentGiven: true);
        await clients.AddAsync(existing, CancellationToken.None);
        var handler = new ConfirmClientImportHandler(new CreateClientHandler(clients), clients);

        var results = await handler.HandleAsync(
            new ConfirmClientImportCommand(Tenant, [new ClientImportConfirmRow(2, "Ірина", "Мороз", "new@example.com", "+380671234567", existing.Id.Value)]),
            CancellationToken.None);

        Assert.NotNull(Assert.Single(results).Created);
        Assert.Equal("old@example.com", existing.Email);
        Assert.Equal("+380671234567", existing.Phone);
        Assert.Single(await clients.SearchAsync(Tenant, null, 0, 50, CancellationToken.None));
    }

    // #7485 (D27-S4, DEC-277 item 4) — a repeated import is idempotent: the people the first pass created are in the space, so the same file read again offers a merge for every
    // row that carries a phone or an email, and a «create» that ignores that offer is refused by the same guards a typed-in student meets. The second pass adds nobody.
    private const string TwoPeople = "Ірина Мороз,067 123 45 67\nОлена Петрук,olena@example.com\n";

    [Fact]
    public async Task TheSameFileTwice_SecondPassOffersTheMergeForEveryRowWithAContact_AndNoRowIsReadyToCreate()
    {
        var clients = new FakeClientRepository();
        var confirm = new ConfirmClientImportHandler(new CreateClientHandler(clients), clients);
        var first = await Parse(TwoPeople, clients);
        Assert.Equal(2, first.ReadyCount);

        var created = await confirm.HandleAsync(new ConfirmClientImportCommand(Tenant, first.Rows.Select(r => new ClientImportConfirmRow(r.Row.RowNumber, r.Draft!.FirstName, r.Draft.LastName, r.Draft.Email, r.Draft.Phone)).ToList()), CancellationToken.None);
        Assert.All(created, r => Assert.NotNull(r.Created));

        var second = await Parse(TwoPeople, clients);

        Assert.Equal(0, second.ReadyCount);
        Assert.Equal(2, second.ProblemCount);
        Assert.Equal(
            [DomainErrorCodes.Crm.ImportPhoneExists, DomainErrorCodes.Crm.ImportEmailExists],
            second.Rows.Select(r => r.Problem ?? string.Empty).ToArray());
        Assert.All(second.Rows, r => Assert.NotNull(r.ExistingClientId));
    }

    [Fact]
    public async Task TheSameFileTwice_CreatingTheRowsAgainWithoutTheMerge_IsRefused_AndNobodyIsAdded()
    {
        var clients = new FakeClientRepository();
        var confirm = new ConfirmClientImportHandler(new CreateClientHandler(clients), clients);
        var rows = new List<ClientImportConfirmRow>
        {
            new(2, "Ірина", "Мороз", null, "+380671234567"),
            new(3, "Олена", "Петрук", "olena@example.com", null),
        };
        await confirm.HandleAsync(new ConfirmClientImportCommand(Tenant, rows), CancellationToken.None);
        var before = (await clients.SearchAsync(Tenant, null, 0, 50, CancellationToken.None)).Count;

        var again = await confirm.HandleAsync(new ConfirmClientImportCommand(Tenant, rows), CancellationToken.None);

        Assert.All(again, r => Assert.NotNull(r.Error));
        Assert.Equal(before, (await clients.SearchAsync(Tenant, null, 0, 50, CancellationToken.None)).Count);
    }

    [Fact]
    public async Task ARowWithOnlyAnEmail_IsReady_AndMatchesAnExistingStudentByThatEmailOnTheSecondPass()
    {
        var clients = new FakeClientRepository();
        var existing = Client.Create(Tenant, "Олена", "Петрук", "olena@example.com", null, gdprConsentGiven: true);
        await clients.AddAsync(existing, CancellationToken.None);

        var row = Assert.Single((await Parse("Олена Петрук,OLENA@example.com", clients)).Rows);

        Assert.Equal(DomainErrorCodes.Crm.ImportEmailExists, row.Problem);
        Assert.Equal(existing.Id.Value, row.ExistingClientId);
    }

    [Fact]
    public async Task Confirm_Merge_IntoAStudentThatIsNotThere_IsAVisibleFailureForThatRow()
    {
        var clients = new FakeClientRepository();
        var handler = new ConfirmClientImportHandler(new CreateClientHandler(clients), clients);

        var results = await handler.HandleAsync(
            new ConfirmClientImportCommand(Tenant, [new ClientImportConfirmRow(2, "Ірина", "Мороз", null, "+380671234567", Guid.NewGuid())]),
            CancellationToken.None);

        Assert.Equal(DomainErrorCodes.Crm.ClientNotFound, Assert.Single(results).Error);
    }
}
