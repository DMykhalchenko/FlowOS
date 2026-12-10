// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;

namespace FlowOS.Modules.LearningPaths.Application.Commands;

public sealed record CreateLearningPathCommand(PlanOwner Owner, string Slug, string Title, PathFormSpec? Form = null, EnrollmentSubject? Audience = null,
    string? DisciplineKey = null, string? SecondDisciplineKey = null);

public sealed class CreateLearningPathHandler
{
    private readonly ILearningPathRepository _repository;
    public CreateLearningPathHandler(ILearningPathRepository repository) => _repository = repository;

    public async Task<LearningPathDetailDto> HandleAsync(CreateLearningPathCommand command, CancellationToken cancellationToken)
    {
        var slug = command.Slug.Trim().ToLowerInvariant();
        if (await _repository.SlugExistsAsync(command.Owner, slug, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException("learning_path.slug_taken");

        var now = DateTimeOffset.UtcNow;
        var path = LearningPath.Create(command.Owner, slug, command.Title, now, command.Form, command.Audience);
        if (command.DisciplineKey is not null || command.SecondDisciplineKey is not null)
            path.SetDisciplines(command.DisciplineKey, command.SecondDisciplineKey, now);
        await _repository.AddAsync(path, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return LearningPathDetailDto.From(path);
    }
}
