using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;

namespace FlowOS.Modules.Relationships.Application.Commands;

public sealed record SetStudentDisciplinePreferencesCommand(
    PlatformActorId ActorId,
    IReadOnlyList<string> Disciplines,
    bool Skip = false);

public sealed class SetStudentDisciplinePreferencesHandler
{
    private readonly IStudentProfileRepository _repository;

    public SetStudentDisciplinePreferencesHandler(IStudentProfileRepository repository)
        => _repository = repository;

    public async Task<StudentProfileDto> HandleAsync(
        SetStudentDisciplinePreferencesCommand command,
        CancellationToken ct)
    {
        var profile = await _repository.FindByActorAsync(command.ActorId, ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException("student.profile_not_found");

        if (command.Skip)
            profile.SkipDisciplineOnboarding();
        else
            profile.SetDisciplinePreferences(command.Disciplines);

        await _repository.SaveChangesAsync(ct).ConfigureAwait(false);
        return StudentProfileDto.From(profile);
    }
}
