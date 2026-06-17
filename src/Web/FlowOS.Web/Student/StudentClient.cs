using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;

namespace FlowOS.Web.Student;

public interface IStudentClient
{
    Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task<StudentProfileDto> SetDisciplinePreferencesAsync(PlatformActorId actorId, IReadOnlyList<string> disciplines, CancellationToken cancellationToken);
    Task<StudentProfileDto> SkipOnboardingAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}

public sealed class StudentClient : IStudentClient
{
    private readonly GetStudentProfileHandler _get;
    private readonly SetStudentDisciplinePreferencesHandler _setPreferences;

    public StudentClient(
        GetStudentProfileHandler get,
        SetStudentDisciplinePreferencesHandler setPreferences)
    {
        _get = get;
        _setPreferences = setPreferences;
    }

    public Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => _get.HandleAsync(new GetStudentProfileQuery(actorId), cancellationToken);

    public Task<StudentProfileDto> SetDisciplinePreferencesAsync(PlatformActorId actorId, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
        => _setPreferences.HandleAsync(new SetStudentDisciplinePreferencesCommand(actorId, disciplines), cancellationToken);

    public Task<StudentProfileDto> SkipOnboardingAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => _setPreferences.HandleAsync(new SetStudentDisciplinePreferencesCommand(actorId, [], Skip: true), cancellationToken);
}
