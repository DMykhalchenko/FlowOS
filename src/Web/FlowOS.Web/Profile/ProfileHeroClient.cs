using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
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

    public ProfileHeroClient(
        IPractitionerClient practitioners,
        IStudentClient students,
        GetConductedClassCountQueryHandler conductedCount,
        GetAttendedClassCountQueryHandler attendedCount)
    {
        _practitioners = practitioners;
        _students = students;
        _conductedCount = conductedCount;
        _attendedCount = attendedCount;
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
        var primaryElement = profile.Disciplines.Count > 0 ? profile.Disciplines[0].Element : DefaultElement;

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
            DefaultElement,
            IsHost: false,
            Slug: null);
    }

    private static int WholeYearsSince(DateTimeOffset from)
    {
        var now = DateTimeOffset.UtcNow;
        var years = now.Year - from.Year;
        if (now < from.AddYears(years))
            years--;
        return years < 0 ? 0 : years;
    }
}
