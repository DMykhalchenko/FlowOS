// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Application.Commands;

/// <summary>
/// #5514 — writes the whole «Соцмережі» category in one commit: the editor is a §4a batch form that saves
/// all seven rows every time, so the command carries the complete set and an ABSENT (or blank) network is
/// how that network is cleared. One command covers set/replace/clear, mirroring
/// <see cref="SetPractitionerBioCommand"/>'s "blank clears" contract.
/// </summary>
/// <remarks>
/// Every value is parsed BEFORE the first mutation, so a batch containing one unparsable row writes
/// nothing at all. A partial write would leave the editor showing values that are not what is stored —
/// which on a form whose whole point is that its rows commit together is worse than a refusal. WHICH row
/// was wrong is said by the editor, which validates each field with the same value object before it
/// submits; this rejection carries only the code, because a per-network code would need seven localizer
/// entries to say the one sentence the field already says next to itself.
/// </remarks>
public sealed record SetPractitionerSocialLinksCommand(
    PlatformActorId ActorId,
    IReadOnlyDictionary<SocialNetwork, string?> Links);

public sealed class SetPractitionerSocialLinksHandler
{
    private readonly IPractitionerProfileRepository _repository;

    public SetPractitionerSocialLinksHandler(IPractitionerProfileRepository repository)
        => _repository = repository;

    public async Task<PractitionerProfileDto> HandleAsync(
        SetPractitionerSocialLinksCommand command,
        CancellationToken cancellationToken)
    {
        var profile = await _repository.FindByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("practitioner.profile_not_found");

        var parsed = new List<PractitionerSocialLink>(command.Links.Count);
        var cleared = new List<SocialNetwork>(command.Links.Count);

        foreach (var (network, value) in command.Links)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                cleared.Add(network);
                continue;
            }

            if (!PractitionerSocialLink.TryCreate(network, value, out var link))
                throw new InvalidOperationException("practitioner.social_link_invalid");

            parsed.Add(link);
        }

        foreach (var network in cleared)
            profile.ClearSocialLink(network);

        foreach (var link in parsed)
            profile.SetSocialLink(link);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return PractitionerProfileDto.From(profile);
    }
}
