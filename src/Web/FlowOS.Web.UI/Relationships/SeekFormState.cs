// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Web.Relationships;

/// <summary>
/// The chips of the «Шукаю» form (boards SeekForm, DeskSeekForm; D52-X63): Що, Формат, Коли (days + part of the day), Рівень. The same
/// state travels in the address — the sign-in link's return, the guest door's refusal redirect — so a choice survives a round trip
/// that leaves the circuit (<see cref="ToQuery"/> / <see cref="FromQuery"/>).
/// </summary>
internal sealed record SeekFormState(
    string? Discipline, SessionFormat? Format, SeekDays Days, PartsOfDay Parts, SeekLevel? Level, string? City = null, string? District = null)
{
    public static readonly SeekFormState Empty = new(null, null, SeekDays.None, PartsOfDay.None, null);

    public static readonly SeekDays[] Week =
        [SeekDays.Monday, SeekDays.Tuesday, SeekDays.Wednesday, SeekDays.Thursday, SeekDays.Friday, SeekDays.Saturday, SeekDays.Sunday];

    public static readonly PartsOfDay[] DayParts = [PartsOfDay.Morning, PartsOfDay.Day, PartsOfDay.Evening];

    public static readonly SessionFormat[] Formats = [SessionFormat.Group, SessionFormat.Individual, SessionFormat.Online];

    public static readonly SeekLevel[] Levels = [SeekLevel.Beginner, SeekLevel.Experienced];

    private const SeekDays AllDays = SeekDays.Monday | SeekDays.Tuesday | SeekDays.Wednesday | SeekDays.Thursday
        | SeekDays.Friday | SeekDays.Saturday | SeekDays.Sunday;

    private const PartsOfDay AllParts = PartsOfDay.Morning | PartsOfDay.Day | PartsOfDay.Evening;

    /// <summary>Формат and Коли are required; Що and Рівень are not (the board marks them «необовʼязково»).</summary>
    public bool IsComplete => Format is not null && Days != SeekDays.None && Parts != PartsOfDay.None;

    /// <summary>D52-X63p: the general form also needs a city unless the class is online; a space's or teacher's link already says where.</summary>
    public bool IsCompleteFor(SeekTargetKind kind) =>
        IsComplete && (kind != SeekTargetKind.General || Format == SessionFormat.Online || City is not null);

    // A district belongs to its city, so another city starts with «будь-де».
    public SeekFormState PickCity(string city) => string.Equals(city, City, StringComparison.Ordinal) ? this : this with { City = city, District = null };

    public SeekWhen When => new(Days, Parts, null);

    public SeekFormState ToggleDay(SeekDays day) => this with { Days = Days ^ day };

    public SeekFormState TogglePart(PartsOfDay part) => this with { Parts = Parts ^ part };

    // One discipline, or none: a second tap on the chosen one clears it, and «Інше» is «none» spelled as a chip.
    public SeekFormState PickDiscipline(string? discipline) =>
        this with { Discipline = discipline is not null && string.Equals(discipline, Discipline, StringComparison.Ordinal) ? null : discipline };

    public SeekFormState PickLevel(SeekLevel level) => this with { Level = Level == level ? null : level };

    public IReadOnlyList<KeyValuePair<string, string>> ToQuery()
    {
        var query = new List<KeyValuePair<string, string>>();
        if (Discipline is not null)
            query.Add(new("what", Discipline));
        if (Format is { } format)
            query.Add(new("format", format.ToString()));
        if (Days != SeekDays.None)
            query.Add(new("days", ((int)Days).ToString(CultureInfo.InvariantCulture)));
        if (Parts != PartsOfDay.None)
            query.Add(new("parts", ((int)Parts).ToString(CultureInfo.InvariantCulture)));
        if (Level is { } level)
            query.Add(new("level", level.ToString()));
        if (City is not null)
            query.Add(new("city", City));
        if (District is not null)
            query.Add(new("district", District));
        return query;
    }

    // Anything the address cannot vouch for is dropped, never guessed: a hand-edited link lands on an emptier form, not a wrong one.
    public static SeekFormState FromQuery(string? discipline, string? format, string? days, string? parts, string? level, string? city = null, string? district = null) => new(
        string.IsNullOrWhiteSpace(discipline) ? null : discipline.Trim(),
        Enum.TryParse<SessionFormat>(format, ignoreCase: false, out var f) && Formats.Contains(f) ? f : null,
        int.TryParse(days, NumberStyles.None, CultureInfo.InvariantCulture, out var d) ? (SeekDays)d & AllDays : SeekDays.None,
        int.TryParse(parts, NumberStyles.None, CultureInfo.InvariantCulture, out var p) ? (PartsOfDay)p & AllParts : PartsOfDay.None,
        Enum.TryParse<SeekLevel>(level, ignoreCase: false, out var l) && Levels.Contains(l) ? l : null,
        string.IsNullOrWhiteSpace(city) ? null : city.Trim(),
        string.IsNullOrWhiteSpace(district) ? null : district.Trim());

    public static SeekFormState Of(SeekRequestDraft draft) => new(draft.Discipline, draft.Format, draft.Days, draft.Parts, draft.Level, draft.City, draft.District);

    public SeekRequestDraft ToDraft() => new(Discipline, Format, Days, Parts, Level, City, District);

    /// <summary>The choice with what this form cannot offer dropped: a discipline that is not on it, a place the catalogue does not know, any place on a link that already says where.</summary>
    public SeekFormState On(SeekFormView form, IDisciplineTaxonomyReader taxonomy, ICityReference cities)
    {
        var general = form.Kind == SeekTargetKind.General;
        var offered = general ? taxonomy.GetAll().Where(e => !e.Confidential).Select(e => e.Name) : form.Disciplines.Select(d => d.Key);
        var state = Discipline is { } what && !offered.Contains(what, StringComparer.Ordinal) ? this with { Discipline = null } : this;
        if (!general || !cities.TryGetBySlug(City ?? string.Empty, out var known))
            return state with { City = null, District = null };
        return known.TryGetDistrict(District, out _) ? state : state with { District = null };
    }

    public static string AppendTo(string path, IEnumerable<KeyValuePair<string, string>> query)
    {
        var parts = query.Select(kv => Uri.EscapeDataString(kv.Key) + "=" + Uri.EscapeDataString(kv.Value)).ToList();
        return parts.Count == 0 ? path : path + "?" + string.Join("&", parts);
    }
}
