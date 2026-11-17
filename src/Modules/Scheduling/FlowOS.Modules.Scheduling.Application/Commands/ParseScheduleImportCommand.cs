// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// #4335 — one line of raw input the host pasted or uploaded (a CSV row, or one row of a table
// copied from a spreadsheet). Always kept alongside its parse outcome so a failed row can show the
// host exactly what it read, rather than a row silently vanishing between paste and review.
public sealed record ScheduleImportRow(int RowNumber, string RawText);

// #4335 — the parsed, not-yet-created shape of one row. Field-for-field aligned with
// CreateScheduleSlotCommand so confirming is a direct map, not a translation. Date/StartTime/EndTime
// are wall-clock in the studio's zone — this layer never resolves a time zone (that is a Web-layer
// concern, StudioTime, same as the manual create form); the Web layer converts to a UTC instant
// before calling confirm, exactly as CreateSlotPage already does for a manually-typed time.
public sealed record ScheduleImportDraftSlot(
    string Title,
    DateOnly Date,
    TimeOnly StartTime,
    TimeOnly EndTime,
    int Capacity,
    string Discipline,
    // A hall/instructor name found in the row that matched an existing tenant record resolves to its
    // Id; one that did not is carried as the raw name so the review UI can offer a manual pick —
    // never silently dropped, never silently guessed.
    HallId? HallId,
    string? UnmatchedHallName,
    StudioInstructorId? InstructorId,
    string? UnmatchedInstructorName,
    long? PriceKopecks,
    string? Description);

// #4335 — a row either parsed into a draft or failed with a reason the review UI can show next to
// the row's original text; never both, never neither. The factory methods are the only way to build
// one, so a row can never silently disappear from the result set.
public sealed record ScheduleImportRowResult
{
    public required ScheduleImportRow Row { get; init; }
    public ScheduleImportDraftSlot? Draft { get; private init; }
    public string? ParseError { get; private init; }

    public static ScheduleImportRowResult Success(ScheduleImportRow row, ScheduleImportDraftSlot draft) =>
        new() { Row = row, Draft = draft };

    public static ScheduleImportRowResult Failure(ScheduleImportRow row, string errorKey) =>
        new() { Row = row, ParseError = errorKey };

    // A row skipped because it looked like a header — Draft and ParseError both stay null, but the
    // row is still in the result set (peer review, #4335 PR #4339): the heuristic can be wrong about
    // an actual data row, and that must stay visible for the host to catch, not vanish silently.
    public bool IsSkippedHeader { get; private init; }

    public static ScheduleImportRowResult SkippedHeader(ScheduleImportRow row) =>
        new() { Row = row, IsSkippedHeader = true };
}

public sealed record ScheduleImportResult(IReadOnlyList<ScheduleImportRowResult> Rows)
{
    public int ParsedCount => Rows.Count(r => r.Draft is not null);
    public int FailedCount => Rows.Count(r => r.ParseError is not null);
}

// #4335 — RawInput is whatever the host pasted (a table copied from Google Sheets, which browsers
// paste as tab-separated) or the text content of an uploaded .csv file (comma or semicolon
// separated). The delimiter is auto-detected per line rather than declared by the caller, so one
// entry point handles both without the host having to know or say which one they have.
public sealed record ParseScheduleImportCommand(TenantId TenantId, string RawInput);

public sealed class ParseScheduleImportHandler
{
    // Fixed v1 column order (open question #1 in the domain design — a header-row-driven mapping UI
    // is a fast-follow, not v1): Title, Date, StartTime, EndTime, Capacity, Discipline, then optional
    // Hall, Instructor, Price, Description.
    private const int MinColumns = 6;
    private static readonly char[] Delimiters = ['\t', ';', ','];
    private static readonly string[] DateFormats = ["yyyy-MM-dd", "dd.MM.yyyy", "dd/MM/yyyy", "d.M.yyyy"];
    private static readonly string[] TimeFormats = ["HH:mm", "H:mm", "HH.mm"];

    private readonly IHallRepository _halls;
    private readonly IStudioInstructorRepository _instructors;
    private readonly IDisciplineTaxonomyReader _taxonomy;

    public ParseScheduleImportHandler(
        IHallRepository halls, IStudioInstructorRepository instructors, IDisciplineTaxonomyReader taxonomy)
    {
        _halls = halls;
        _instructors = instructors;
        _taxonomy = taxonomy;
    }

    public async Task<ScheduleImportResult> HandleAsync(
        ParseScheduleImportCommand command, CancellationToken cancellationToken)
    {
        var halls = await _halls.GetByTenantAsync(command.TenantId, cancellationToken).ConfigureAwait(false);
        var instructors = await _instructors.GetByTenantAsync(command.TenantId, cancellationToken).ConfigureAwait(false);

        var lines = (command.RawInput ?? string.Empty)
            .Split('\n')
            .Select(line => line.TrimEnd('\r'))
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .ToList();

        var results = new List<ScheduleImportRowResult>();
        var rowNumber = 0;

        foreach (var line in lines)
        {
            rowNumber++;
            var fields = SplitFields(line);
            var row = new ScheduleImportRow(rowNumber, line);

            // A header row is not a parse failure — it is simply not data — but the heuristic can be
            // wrong about a genuinely malformed FIRST data row (e.g. a typo in both time and
            // capacity), so it is still recorded (never dropped from Rows), just not counted as
            // parsed or failed.
            if (rowNumber == 1 && LooksLikeHeader(fields))
            {
                results.Add(ScheduleImportRowResult.SkippedHeader(row));
                continue;
            }

            if (fields.Length < MinColumns)
            {
                results.Add(ScheduleImportRowResult.Failure(row, DomainErrorCodes.Schedule.ImportRowTooFewColumns));
                continue;
            }

            var (draft, error) = ParseRow(fields, halls, instructors, _taxonomy);
            results.Add(error is not null
                ? ScheduleImportRowResult.Failure(row, error)
                : ScheduleImportRowResult.Success(row, draft!));
        }

        return new ScheduleImportResult(results);
    }

    /// <summary>DEC-251 (#7430): one line parsed again after the host corrected it — the same rules as a pasted row (columns, discipline, hall and leader matching), without the
    /// header heuristic, which only ever applies to the first line of a paste. The row keeps its number, so it lands back where it was in the batch.</summary>
    public async Task<ScheduleImportRowResult> ParseRowAsync(TenantId tenantId, ScheduleImportRow row, CancellationToken cancellationToken)
    {
        var halls = await _halls.GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var instructors = await _instructors.GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);

        var fields = SplitFields(row.RawText);
        if (fields.Length < MinColumns)
            return ScheduleImportRowResult.Failure(row, DomainErrorCodes.Schedule.ImportRowTooFewColumns);

        var (draft, error) = ParseRow(fields, halls, instructors, _taxonomy);
        return error is not null ? ScheduleImportRowResult.Failure(row, error) : ScheduleImportRowResult.Success(row, draft!);
    }

    private static string[] SplitFields(string line)
    {
        var delimiter = Delimiters.FirstOrDefault(line.Contains);
        var raw = delimiter == default(char) ? [line] : line.Split(delimiter);
        return [.. raw.Select(f => f.Trim())];
    }

    // A header names its columns in words, so Date/StartTime/Capacity — the columns with the
    // narrowest valid shape — fail to parse on a header row and pass on every real data row.
    private static bool LooksLikeHeader(string[] fields) =>
        fields.Length >= MinColumns
        && !TryParseCapacity(fields[4], out _)
        && !TryParseTime(fields[2], out _);

    private static (ScheduleImportDraftSlot? Draft, string? Error) ParseRow(
        string[] fields,
        IReadOnlyList<Hall> halls,
        IReadOnlyList<StudioInstructor> instructors,
        IDisciplineTaxonomyReader taxonomy)
    {
        var title = fields[0];
        if (string.IsNullOrWhiteSpace(title))
            return (null, DomainErrorCodes.Schedule.ImportTitleRequired);

        if (!TryParseDate(fields[1], out var date))
            return (null, DomainErrorCodes.Schedule.ImportDateUnparseable);

        if (!TryParseTime(fields[2], out var startTime))
            return (null, DomainErrorCodes.Schedule.ImportStartTimeUnparseable);

        if (!TryParseTime(fields[3], out var endTime))
            return (null, DomainErrorCodes.Schedule.ImportEndTimeUnparseable);

        if (endTime <= startTime)
            return (null, DomainErrorCodes.Schedule.ImportTimeRangeInvalid);

        if (!TryParseCapacity(fields[4], out var capacity))
            return (null, DomainErrorCodes.Schedule.ImportCapacityInvalid);

        var discipline = fields[5];
        if (string.IsNullOrWhiteSpace(discipline))
            return (null, DomainErrorCodes.Schedule.ImportDisciplineRequired);

        // Caught here rather than left to surface only at confirm time, so an unknown discipline
        // shows up in the review table next to the row it came from, not after the host has already
        // accepted the batch.
        if (!taxonomy.TryGetElement(discipline, out _))
            return (null, DomainErrorCodes.Schedule.ImportDisciplineUnknown);

        var hallName = fields.Length > 6 ? fields[6] : null;
        var instructorName = fields.Length > 7 ? fields[7] : null;

        long? priceKopecks = null;
        if (fields.Length > 8 && !string.IsNullOrWhiteSpace(fields[8]))
        {
            if (!TryParsePriceUah(fields[8], out var priceUah) || priceUah < 0)
                return (null, DomainErrorCodes.Schedule.ImportPriceUnparseable);

            priceKopecks = (long)Math.Round(priceUah * 100m, MidpointRounding.AwayFromZero);
        }

        var description = fields.Length > 9 && !string.IsNullOrWhiteSpace(fields[9]) ? fields[9] : null;

        var (hallId, unmatchedHall) = MatchHall(hallName, halls);
        var (instructorId, unmatchedInstructor) = MatchInstructor(instructorName, instructors);

        var draft = new ScheduleImportDraftSlot(
            title, date, startTime, endTime, capacity, discipline,
            hallId, unmatchedHall, instructorId, unmatchedInstructor, priceKopecks, description);

        return (draft, null);
    }

    // v1 fuzzy match (open question #3 — the threshold/algorithm is a product tuning call, not fixed
    // here): exact case-insensitive match first, then a substring match either direction. Anything
    // narrower is left unmatched rather than guessed.
    internal static (HallId? Id, string? Unmatched) MatchHall(string? name, IReadOnlyList<Hall> halls)
    {
        if (string.IsNullOrWhiteSpace(name))
            return (null, null);

        var match = halls.FirstOrDefault(h => string.Equals(h.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? halls.FirstOrDefault(h =>
                h.Name.Contains(name, StringComparison.OrdinalIgnoreCase)
                || name.Contains(h.Name, StringComparison.OrdinalIgnoreCase));

        return match is null ? (null, name) : (match.Id, null);
    }

    internal static (StudioInstructorId? Id, string? Unmatched) MatchInstructor(
        string? name, IReadOnlyList<StudioInstructor> instructors)
    {
        if (string.IsNullOrWhiteSpace(name))
            return (null, null);

        var match = instructors.FirstOrDefault(i => string.Equals(i.DisplayName, name, StringComparison.OrdinalIgnoreCase))
            ?? instructors.FirstOrDefault(i =>
                i.DisplayName.Contains(name, StringComparison.OrdinalIgnoreCase)
                || name.Contains(i.DisplayName, StringComparison.OrdinalIgnoreCase));

        return match is null ? (null, name) : (match.Id, null);
    }

    private static bool TryParseDate(string text, out DateOnly date) =>
        DateOnly.TryParseExact(text, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date)
        || DateOnly.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    private static bool TryParseTime(string text, out TimeOnly time) =>
        TimeOnly.TryParseExact(text, TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out time)
        || TimeOnly.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);

    // Peer review, #4335 PR #4339 — NumberStyles.Number allows a thousands separator and .NET does
    // not validate group sizes, so "350,00" (a Ukrainian host's ordinary comma-decimal price) parsed
    // as 35000, not 350: a silent 100x price corruption that a bare price like "250" can never expose
    // (both interpretations agree on an integer with no separator). A comma is normalized to a decimal
    // point rather than accepted as a thousands separator: it is the far more common way a price gets
    // typed here, and an ambiguous input with more than one separator now fails the row loudly
    // (schedule.import.price_unparseable) instead of silently multiplying it.
    private static bool TryParsePriceUah(string text, out decimal value) =>
        decimal.TryParse(
            text.Replace(',', '.'),
            NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite,
            CultureInfo.InvariantCulture,
            out value);

    private static bool TryParseCapacity(string text, out int capacity)
    {
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out capacity) && capacity > 0)
            return true;

        capacity = 0;
        return false;
    }
}
