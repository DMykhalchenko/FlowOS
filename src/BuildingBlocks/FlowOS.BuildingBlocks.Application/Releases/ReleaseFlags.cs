// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Application.Releases;

/// <summary>
/// The catalogue of declared release flags. A flag is declared here as a <c>static readonly</c>
/// <see cref="ReleaseFlag"/> and added to <see cref="All"/>; read it through
/// <see cref="IReleaseFlagGate"/>, never by its configuration key directly.
///
/// <para>The catalogue is intentionally empty until unfinished user-visible behaviour actually needs to
/// merge dark — a flag with no caller is a guard that decides nothing. How to declare one, its
/// default-off config convention, and the lifecycle are in <c>docs/architecture/feature-flags.md</c>
/// (TRC-FEATURE-FLAGS-001); when to flag is <c>docs/process/feature-flags.md</c>
/// (TRC-PROC-FEATURE-FLAGS-001).</para>
/// </summary>
public static class ReleaseFlags
{
    /// <summary>Every declared release flag. The lifecycle guards (owner/name/deadline/uniqueness) run
    /// over this collection, so a newly declared flag must be added here to be governed.</summary>
    public static readonly IReadOnlyList<ReleaseFlag> All = [];
}
