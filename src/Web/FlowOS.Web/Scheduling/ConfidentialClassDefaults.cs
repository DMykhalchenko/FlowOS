// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Commands;

namespace FlowOS.Web.Scheduling;

// D52-X10b (#7673, layers 8–9) — the composition root's answer to «is this class confidential by default»: its discipline is one the taxonomy marks (psychological support, post-injury), or its leader declared one of the audiences
// the owner named (D52-X10 Q1: veterans, military families, displaced, pregnant). The whole rule is dark until Release.Scheduling.ConfidentialClass is on, so nothing is stamped and nothing changes for anyone before the owner says so.
internal sealed class ConfidentialClassDefaults(IDisciplineTaxonomyReader taxonomy, IReleaseFlagGate flags, IPractitionerProfileRepository profiles) : IConfidentialClassDefaults
{
    public async Task<bool> ForClassAsync(string? discipline, IReadOnlyList<string> classAudiences, Guid leaderActorId, CancellationToken cancellationToken)
    {
        if (!flags.IsEnabled(ReleaseFlags.SchedulingConfidentialClass))
            return false;

        if (HasConfidentialAudience(classAudiences))
            return true;

        if (!string.IsNullOrWhiteSpace(discipline)
            && taxonomy.GetAll().Any(e => e.Confidential && string.Equals(e.Name, discipline.Trim(), StringComparison.OrdinalIgnoreCase)))
            return true;

        var profile = await profiles.FindByActorAsync(new PlatformActorId(leaderActorId), cancellationToken).ConfigureAwait(false);
        return profile is not null && HasConfidentialAudience(profile.Audiences);
    }

    internal static bool HasConfidentialAudience(IEnumerable<string>? audiences)
        => audiences is not null && audiences.Any(a => AudienceCatalogue.ConfidentialByDefault.Contains(a, StringComparer.OrdinalIgnoreCase));
}
