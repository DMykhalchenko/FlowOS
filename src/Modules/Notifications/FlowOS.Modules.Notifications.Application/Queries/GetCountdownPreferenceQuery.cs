// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Taxonomy;

namespace FlowOS.Modules.Notifications.Application.Queries;

// WhenUnset — the answer for a person who never picked a value: the strip's by default, the leader push has its own (DEC-454).
public sealed record GetCountdownPreferenceQuery(PlatformActorId ActorId, CountdownThreshold WhenUnset = CountdownThresholdDefault.Value);

// The effective threshold: what the person picked, or the default (#7371).
public sealed class GetCountdownPreferenceHandler
{
    private readonly ICountdownPreferenceRepository _repository;

    public GetCountdownPreferenceHandler(ICountdownPreferenceRepository repository) => _repository = repository;

    public async Task<CountdownThreshold> HandleAsync(GetCountdownPreferenceQuery query, CancellationToken cancellationToken)
    {
        var preference = await _repository.FindAsync(query.ActorId, cancellationToken).ConfigureAwait(false);
        return preference?.Threshold ?? query.WhenUnset;
    }
}
