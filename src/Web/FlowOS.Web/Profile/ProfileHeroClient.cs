using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;

namespace FlowOS.Web.Profile;

public interface IProfileHeroClient
{
    Task<ProfileHeroDto?> GetPractitionerHeroAsync(PlatformActorId actorId, bool isHost, CancellationToken ct);
    Task<ProfileHeroDto?> GetStudentHeroAsync(PlatformActorId actorId, CancellationToken ct);
}

public sealed class ProfileHeroClient : IProfileHeroClient
{
    // Neutral default element when no discipline carries one (matches the persistence-layer fallback).
    private const string DefaultElement = "Wood";

    private readonly IPractitionerClient _practitioners;
    private readonly IStudentClient _students;
    private readonly GetConductedClassCountQueryHandler _conductedCount;
    private readonly GetAttendedClassCountQueryHandler _attendedCount;
    private readonly IDisciplineTaxonomyReader _taxonomy;

    public ProfileHeroClient(
        IPractitionerClient practitioners,
        IStudentClient students,
        GetConductedClassCountQueryHandler conductedCount,
        GetAttendedClassCountQueryHandler attendedCount,
        IDisciplineTaxonomyReader taxonomy)
    {
        _practitioners = practitioners;
        _students = students;
        _conductedCount = conductedCount;
        _attendedCount = attendedCount;
        _taxonomy = taxonomy;
    }

    public async Task<ProfileHeroDto?> GetPractitionerHeroAsync(PlatformActorId actorId, bool isHost, CancellationToken ct)
    {
        var profile = await _practitioners.GetOwnProfileAsync(actorId, ct).ConfigureAwait(false);
        if (profile is null)
            return null;

        var classCount = await _conductedCount
            .HandleAsync(new GetConductedClassCountQuery(TrustSubjectRef.From(actorId)), ct)
            .ConfigureAwait(false);

        var disciplineNames = profile.Disciplines.Select(d => d.Name).ToList();
        // Aura HUE = the real discipline-element blend (#2063), not a single first-declared element.
        var auraWeights = Blend(profile.Disciplines.Select(d => d.Element));
        var primaryElement = Dominant(auraWeights, DefaultElement);

        return new ProfileHeroDto(
            profile.DisplayName,
            profile.Location,
            WholeYearsSince(profile.CreatedAtUtc),
            classCount,
            ShowPracticeTime: true,
            ShowGallery: true,
            profile.GalleryRefs,
            profile.AvatarRef,
            disciplineNames,
            primaryElement,
            auraWeights,
            isHost,
            profile.Slug);
    }

    public async Task<ProfileHeroDto?> GetStudentHeroAsync(PlatformActorId actorId, CancellationToken ct)
    {
        var profile = await _students.GetOwnProfileAsync(actorId, ct).ConfigureAwait(false);
        if (profile is null)
            return null;

        var classCount = await _attendedCount
            .HandleAsync(new GetAttendedClassCountQuery(TrustSubjectRef.From(actorId)), ct)
            .ConfigureAwait(false);

        // Student disciplines are stored as names — resolve each to its element via the taxonomy, then
        // blend (#2063). Fixes the previous hardcoded "Wood" for every student.
        var auraWeights = Blend(profile.DisciplinePreferences.Select(name =>
            _taxonomy.TryGetElement(name, out var element) ? element : null));
        var primaryElement = Dominant(auraWeights, DefaultElement);

        return new ProfileHeroDto(
            profile.DisplayName,
            profile.Location,
            WholeYearsSince(profile.CreatedAtUtc),
            classCount,
            ShowPracticeTime: true,
            ShowGallery: false,
            GalleryRefs: [],
            AvatarRef: null,
            profile.DisciplinePreferences,
            primaryElement,
            auraWeights,
            IsHost: false,
            Slug: null);
    }

    // Element blend: group the disciplines' elements (case-insensitive, lowercased for the CSS variant),
    // weight = share of the total. Empty when no element resolves.
    internal static IReadOnlyDictionary<string, double> Blend(IEnumerable<string?> elements)
    {
        var counts = elements
            .Where(e => !string.IsNullOrWhiteSpace(e))
            .GroupBy(e => e!.ToLowerInvariant())
            .ToDictionary(g => g.Key, g => (double)g.Count());
        var total = counts.Values.Sum();
        return total <= 0
            ? new Dictionary<string, double>()
            : counts.ToDictionary(kv => kv.Key, kv => kv.Value / total);
    }

    // The blend's dominant element (highest weight), or the neutral fallback when the blend is empty.
    internal static string Dominant(IReadOnlyDictionary<string, double> blend, string fallback)
        => blend.Count == 0 ? fallback : blend.MaxBy(kv => kv.Value).Key;

    private static int WholeYearsSince(DateTimeOffset from)
    {
        var now = DateTimeOffset.UtcNow;
        var years = now.Year - from.Year;
        if (now < from.AddYears(years))
            years--;
        return years < 0 ? 0 : years;
    }
}
