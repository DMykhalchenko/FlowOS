// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Application.Queries;

public sealed record GetPractitionersByDisciplineQuery(string DisciplineName, int Skip = 0, int Take = 20);

public sealed class GetPractitionersByDisciplineHandler
{
    private readonly IPractitionerProfileRepository _repository;

    public GetPractitionersByDisciplineHandler(IPractitionerProfileRepository repository)
        => _repository = repository;

    public async Task<IReadOnlyList<PractitionerProfileDto>> HandleAsync(
        GetPractitionersByDisciplineQuery query,
        CancellationToken cancellationToken)
    {
        var profiles = await _repository
            .GetByDisciplineAsync(query.DisciplineName, query.Skip, query.Take, cancellationToken)
            .ConfigureAwait(false);

        return profiles.Select(PractitionerProfileDto.From).ToList();
    }
}
