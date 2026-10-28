// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Places;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Domain.Places;

namespace FlowOS.Modules.Platform.Infrastructure.Places;

public sealed class ShelterRuleQuery : IShelterRuleQuery
{
    private readonly IPlaceCharacteristicsRepository _repository;

    public ShelterRuleQuery(IPlaceCharacteristicsRepository repository) => _repository = repository;

    public ShelterRule DefaultForStudioLessClass { get; } =
        new(ShelterRuleOutcome.PauseAndShelter, PlaceAmenity.DefaultTransferAfterMinutes);

    public async Task<ShelterRule?> FindAsync(TenantId tenant, CancellationToken cancellationToken)
    {
        var place = await _repository.FindAsync(tenant, cancellationToken).ConfigureAwait(false);
        var shelter = place?.Amenities.FirstOrDefault(a => a.Key == PlaceAmenity.ShelterKey);
        return shelter?.ShelterOutcome is { } outcome
            ? new ShelterRule(Map(outcome), shelter.ShelterTransferAfterMinutes)
            : null;
    }

    private static ShelterRuleOutcome Map(ShelterAlarmOutcome outcome) => outcome switch
    {
        ShelterAlarmOutcome.PauseAndShelter => ShelterRuleOutcome.PauseAndShelter,
        ShelterAlarmOutcome.ContinueOnSite => ShelterRuleOutcome.ContinueOnSite,
        ShelterAlarmOutcome.Cancel => ShelterRuleOutcome.Cancel,
        _ => throw new InvalidOperationException("place.amenity_shelter_outcome_invalid"),
    };
}
