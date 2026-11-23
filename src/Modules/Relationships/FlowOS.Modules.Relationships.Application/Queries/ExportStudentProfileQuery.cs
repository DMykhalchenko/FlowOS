// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Relationships.Application.Queries;

/// <summary>What a person takes with them about the profile they keep as a student (#7673, R8): the name, the disciplines they declared, the city and what they let teachers and spaces see.</summary>
public sealed record ExportStudentProfileQuery(PlatformActorId Person);

public sealed record ExportedStudentProfile(
    string DisplayName,
    IReadOnlyList<string> DisciplinePreferences,
    string? City,
    bool ShareContactPhone,
    bool ShareContactEmail,
    bool ShareContactPhoneWithSpaces,
    bool ShareContactEmailWithSpaces,
    DateTimeOffset CreatedAtUtc);

public sealed class ExportStudentProfileHandler
{
    private readonly IStudentProfileRepository _repository;

    public ExportStudentProfileHandler(IStudentProfileRepository repository) => _repository = repository;

    // Read directly, like the notes of a space: the profile changes after it was created, so a record written when an event drained could never be current, and a profile that predates any such record would be missing.
    // Null when the person holds no profile, so an archive of someone who was never a student carries no empty section.
    public async Task<ExportedStudentProfile?> HandleAsync(ExportStudentProfileQuery query, CancellationToken cancellationToken)
    {
        var profile = await _repository.FindByActorAsync(query.Person, cancellationToken).ConfigureAwait(false);
        if (profile is null)
            return null;

        return new ExportedStudentProfile(
            profile.DisplayName,
            profile.DisciplinePreferences,
            profile.Location?.City,
            profile.ShareContactPhone,
            profile.ShareContactEmail,
            profile.ShareContactPhoneWithSpaces,
            profile.ShareContactEmailWithSpaces,
            profile.CreatedAtUtc);
    }
}
