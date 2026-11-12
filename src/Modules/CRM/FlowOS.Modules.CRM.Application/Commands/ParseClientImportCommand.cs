// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Imports;
using FlowOS.Modules.CRM.Application.Queries;
using ContactEmail = FlowOS.BuildingBlocks.Domain.Contact.Email;

namespace FlowOS.Modules.CRM.Application.Commands;

// Google v2 G1 (#10255) — one line of what the host pasted or uploaded, kept beside its outcome so a row that could not be read still shows
// exactly what was read (the same contract as the schedule import's rows).
public sealed record ClientImportRow(int RowNumber, string RawText);

// The not-yet-created shape of one row. Phone is already the account-key form (+380…), so a number typed as «067 123 45 67» and one stored as
// +380671234567 meet each other in the duplicate check.
public sealed record ClientImportDraft(string FirstName, string LastName, string? Phone, string? Email);

// A row is exactly one of: a draft that can be created now (Problem is null), a draft the host has to decide about (Problem names why, and
// ExistingClientId / DuplicateOfRow say with whom it collides — «Обʼєднати» is the host's call, not this layer's), a failure that needs a
// corrected cell (ParseError), or a header. Nothing is dropped.
public sealed record ClientImportRowResult
{
    public required ClientImportRow Row { get; init; }
    public ClientImportDraft? Draft { get; private init; }
    public string? ParseError { get; private init; }
    public string? Problem { get; private init; }
    public Guid? ExistingClientId { get; private init; }
    public bool IsSkippedHeader { get; private init; }

    // The row repeated a phone or an email of an earlier row of the same file and was folded into it (the earlier row took any field this one
    // had and it lacked). It stays in the list so nothing disappears, but it is not a student of its own.
    public int? MergedIntoRow { get; private init; }

    public bool IsReady => Draft is not null && ParseError is null && Problem is null && MergedIntoRow is null;

    public static ClientImportRowResult Ready(ClientImportRow row, ClientImportDraft draft) => new() { Row = row, Draft = draft };

    public static ClientImportRowResult Failure(ClientImportRow row, string errorKey) => new() { Row = row, ParseError = errorKey };

    // A row whose name was read but whose phone or email was not: the failure keeps what was read (the typed phone or email as written, not canonical), so the review shows
    // whose row it is and the fix form opens filled in.
    public static ClientImportRowResult Failure(ClientImportRow row, string errorKey, ClientImportDraft read) => new() { Row = row, ParseError = errorKey, Draft = read };

    public static ClientImportRowResult SkippedHeader(ClientImportRow row) => new() { Row = row, IsSkippedHeader = true };

    internal ClientImportRowResult WithProblem(string key, Guid? existing = null) =>
        this with { Problem = key, ExistingClientId = existing };

    internal ClientImportRowResult WithDraft(ClientImportDraft draft) => this with { Draft = draft };

    internal ClientImportRowResult MergedInto(int rowNumber) => this with { MergedIntoRow = rowNumber };
}

public enum ClientImportSource
{
    // A pasted table or a file with columns the host named (or none at all, read by the shape of the cells).
    Table,
    // The columns of a Google Contacts CSV export were recognised: nobody has to map them.
    GoogleContacts,
}

public sealed record ClientImportResult(IReadOnlyList<ClientImportRowResult> Rows, ClientImportSource Source)
{
    public int ReadyCount => Rows.Count(r => r.IsReady);
    public int ProblemCount => Rows.Count(r => r.Draft is not null && r.ParseError is null && r.Problem is not null && r.MergedIntoRow is null);
    public int MergedCount => Rows.Count(r => r.MergedIntoRow is not null);
    public int FailedCount => Rows.Count(r => r.ParseError is not null);
}

public sealed record ParseClientImportCommand(TenantId TenantId, string RawInput);

// Paste, a CSV file and a Google Contacts CSV go through this one reader and this one review. With a header row the columns are read from
// the header; without one each cell is read by what it looks like (an «@» is an email, a run of digits is a phone, the rest is the name).
public sealed class ParseClientImportHandler
{
    // The review is read on a phone and created in one go; past this the rest is reported, not read (the design chat's limit, 12.11).
    public const int MaxRows = 500;

    private readonly IClientRepository _clients;

    public ParseClientImportHandler(IClientRepository clients) => _clients = clients;

    public async Task<ClientImportResult> HandleAsync(ParseClientImportCommand command, CancellationToken cancellationToken)
    {
        var table = ClientImportTable.Read(command.RawInput);
        var results = new List<ClientImportRowResult>();
        var columns = table.Count > 0 ? ClientImportColumns.TryRead(table[0].Cells) : null;

        foreach (var line in table)
        {
            var row = new ClientImportRow(line.Number, line.Raw);
            if (columns is not null && line.Number == 1)
            {
                results.Add(ClientImportRowResult.SkippedHeader(row));
                continue;
            }

            if (results.Count(r => !r.IsSkippedHeader) >= MaxRows)
            {
                results.Add(ClientImportRowResult.Failure(new ClientImportRow(line.Number, $"…more than {MaxRows} rows"), DomainErrorCodes.Crm.ImportTooManyRows));
                break;
            }

            results.Add(Parse(row, line.Cells, columns));
        }

        await MarkProblemsAsync(command.TenantId, results, cancellationToken).ConfigureAwait(false);
        return new ClientImportResult(results, columns?.IsGoogleContacts == true ? ClientImportSource.GoogleContacts : ClientImportSource.Table);
    }

    private static ClientImportRowResult Parse(ClientImportRow row, string[] cells, ClientImportColumns? columns)
    {
        var (first, last, phoneText, emailText) = columns is null ? ReadByShape(cells) : ReadByHeader(cells, columns);

        if (string.IsNullOrWhiteSpace(first) && string.IsNullOrWhiteSpace(last))
            return ClientImportRowResult.Failure(row, DomainErrorCodes.Crm.ClientNameRequired);

        string? phone = null;
        if (!string.IsNullOrWhiteSpace(phoneText))
        {
            if (!AccountPhoneKey.TryCreate(phoneText, out var key))
                return ClientImportRowResult.Failure(row, DomainErrorCodes.Crm.ClientPhoneInvalid, new ClientImportDraft(first, last, phoneText, string.IsNullOrWhiteSpace(emailText) ? null : emailText));

            phone = key.Value;
        }

        string? email = null;
        if (!string.IsNullOrWhiteSpace(emailText))
        {
            if (!ContactEmail.TryCreate(emailText, out var parsed))
                return ClientImportRowResult.Failure(row, DomainErrorCodes.Crm.ClientEmailInvalid, new ClientImportDraft(first, last, phone, emailText));

            email = parsed.Value;
        }

        // A single-word name is a first name; the host adds the surname later (the same allowance «Додати учня» makes).
        return ClientImportRowResult.Ready(row, new ClientImportDraft(first, last, phone, email));
    }

    private static (string First, string Last, string? Phone, string? Email) ReadByHeader(string[] cells, ClientImportColumns c)
    {
        string At(int i) => i < cells.Length ? cells[i] : string.Empty;
        // Google writes several values of one kind in one cell, separated by « ::: » — the first is the primary.
        string? FirstValue(IEnumerable<int> indexes) => indexes
            .Select(i => At(i).Split(":::", StringSplitOptions.TrimEntries).FirstOrDefault(v => v.Length > 0))
            .FirstOrDefault(v => !string.IsNullOrEmpty(v));

        var first = string.Join(' ', c.First.Select(At).Where(v => v.Length > 0));
        var last = string.Join(' ', c.Last.Select(At).Where(v => v.Length > 0));
        if (first.Length == 0 && last.Length == 0)
            (first, last) = SplitFullName(string.Join(' ', c.Full.Select(At).Where(v => v.Length > 0)));

        return (first, last, FirstValue(c.Phone), FirstValue(c.Email));
    }

    private static (string First, string Last, string? Phone, string? Email) ReadByShape(string[] cells)
    {
        string? phone = null;
        string? email = null;
        var names = new List<string>();

        foreach (var cell in cells.Where(c => c.Length > 0))
        {
            if (cell.Contains('@', StringComparison.Ordinal)) email ??= cell;
            else if (LooksLikePhone(cell)) phone ??= cell;
            else names.Add(cell);
        }

        var (first, last) = names.Count switch
        {
            0 => (string.Empty, string.Empty),
            1 => SplitFullName(names[0]),
            _ => (names[0], names[1]),
        };

        return (first, last, phone, email);
    }

    private static bool LooksLikePhone(string cell) =>
        cell.Count(char.IsDigit) >= 7 && cell.All(ch => char.IsDigit(ch) || ch is '+' or ' ' or '-' or '(' or ')' or '.' or '/' or ' ');

    // «Ірина Мороз» → first «Ірина», last «Мороз»; the order is the one written, never guessed.
    private static (string First, string Last) SplitFullName(string full)
    {
        var parts = full.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length switch { 0 => (string.Empty, string.Empty), 1 => (parts[0], string.Empty), _ => (parts[0], parts[1]) };
    }

    // Collisions. Inside the file a repeat is folded into the first row that has the phone or the email (that row takes a field this one had and
    // it lacked), so one person is one row; against the space a collision is a problem the host decides, naming the existing student.
    private async Task MarkProblemsAsync(TenantId tenantId, List<ClientImportRowResult> results, CancellationToken cancellationToken)
    {
        var firstByPhone = new Dictionary<string, int>(StringComparer.Ordinal);
        var firstByEmail = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < results.Count; i++)
        {
            if (results[i].Draft is not { } draft || results[i].ParseError is not null)
                continue;

            var into = draft.Phone is not null && firstByPhone.TryGetValue(draft.Phone, out var byPhone) ? byPhone
                : draft.Email is not null && firstByEmail.TryGetValue(draft.Email, out var byEmail) ? byEmail
                : -1;

            if (into >= 0)
            {
                var host = results[into];
                var h = host.Draft!;
                results[into] = host.WithDraft(h with { Phone = h.Phone ?? draft.Phone, Email = h.Email ?? draft.Email });
                results[i] = results[i].MergedInto(host.Row.RowNumber);
                continue;
            }

            if (draft.Phone is not null) firstByPhone[draft.Phone] = i;
            if (draft.Email is not null) firstByEmail[draft.Email] = i;
        }

        for (var i = 0; i < results.Count; i++)
        {
            if (results[i].Draft is not { } draft || results[i].ParseError is not null || results[i].MergedIntoRow is not null)
                continue;

            if (draft.Phone is not null)
            {
                var existing = await _clients.FindByPhoneAsync(tenantId, draft.Phone, cancellationToken).ConfigureAwait(false);
                if (existing.Count > 0)
                {
                    results[i] = results[i].WithProblem(DomainErrorCodes.Crm.ImportPhoneExists, existing[0].Id.Value);
                    continue;
                }
            }

            if (draft.Email is not null)
            {
                var existing = await _clients.FindByEmailAsync(tenantId, draft.Email, cancellationToken).ConfigureAwait(false);
                if (existing is not null)
                    results[i] = results[i].WithProblem(DomainErrorCodes.Crm.ImportEmailExists, existing.Id.Value);
            }
        }
    }
}
