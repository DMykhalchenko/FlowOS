// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Scheduling.Application.Commands;

namespace FlowOS.Web.Scheduling;

// D52-X10b (#7673, layer 8) — the composition root's answer to «is a class of this discipline confidential by default»: the taxonomy says which discipline is (psychological support, post-injury), and the whole rule is dark until
// Release.Scheduling.ConfidentialClass is on, so nothing is stamped and nothing changes for anyone before the owner says so. From layer 9 the leader's audiences join here.
internal sealed class ConfidentialClassDefaults(IDisciplineTaxonomyReader taxonomy, IReleaseFlagGate flags) : IConfidentialClassDefaults
{
    public bool ForDiscipline(string? discipline)
        => !string.IsNullOrWhiteSpace(discipline)
            && flags.IsEnabled(ReleaseFlags.SchedulingConfidentialClass)
            && taxonomy.GetAll().Any(e => e.Confidential && string.Equals(e.Name, discipline.Trim(), StringComparison.OrdinalIgnoreCase));
}
