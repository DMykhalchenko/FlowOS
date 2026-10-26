// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Conversion;

/// <summary>«Заявки за містами · 90 днів» under the lead list (board <c>PlatformLeads</c>, DEC-323 D37-L1).</summary>
public sealed record GetConversionLeadCitiesQuery(DateTimeOffset NowUtc);

public sealed class GetConversionLeadCitiesQueryHandler
{
    public const int WindowDays = 90;

    // The board draws four cities; a list this long is the whole surface for a form that is rare and city-keyed.
    public const int Limit = 20;

    private readonly IConversionLeadRepository _repository;

    public GetConversionLeadCitiesQueryHandler(IConversionLeadRepository repository) => _repository = repository;

    public Task<IReadOnlyList<ConversionLeadCityCount>> HandleAsync(
        GetConversionLeadCitiesQuery query, CancellationToken cancellationToken)
        => _repository.CountByCitySinceAsync(query.NowUtc.AddDays(-WindowDays), Limit, cancellationToken);
}
