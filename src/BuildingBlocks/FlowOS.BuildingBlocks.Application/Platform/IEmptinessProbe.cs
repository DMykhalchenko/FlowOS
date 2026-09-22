// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.BuildingBlocks.Application.Platform;

/// <summary>
/// Whether a source found any row for a person — never a guess. <see cref="Unknown"/> covers a probe
/// that threw, timed out, or could not resolve its own scope for this actor (a client-scoped probe with
/// no linked CRM client, for instance); it is never collapsed into <see cref="Zero"/>
/// (docs/ui/pages/platform/users/spec.md → *The emptiness indicator*, point 1).
/// </summary>
public enum ProbeAnswer
{
    Zero,
    NonZero,
    Unknown,
}

/// <summary>
/// One source in the platform-admin emptiness registry (#5879 second slice). Each module contributes its
/// own probes, one per EF entity that carries a person reference, registered with
/// <c>services.AddScoped&lt;IEmptinessProbe, X&gt;()</c> in that module's own infrastructure extension —
/// the same shape as <c>ISeedScenario</c> (<see cref="System.Collections.Generic.IEnumerable{T}"/>
/// resolved once by a single caller; see <c>FlowOS.Web.Seeding.SeedRunner</c>). Composed in the Web layer
/// (spec, "the count is composed in the Web layer": each module's own <c>DbContext</c> cannot join
/// another). Coverage is enforced by <c>EmptinessProbeRegistryCoverageTests</c>
/// (tests/Architecture/FlowOS.Tests.Architecture/Platform/): every person-carrying entity found across the
/// domain assemblies is either named by a registered probe's <see cref="SourceName"/> or listed in that
/// test's declared-exclusion table with a reason.
/// </summary>
public interface IEmptinessProbe
{
    /// <summary>
    /// Stable identifier, e.g. "Attendance.ActOccurrence" — module + the aggregate/table it reads. Shown
    /// in the page's diagnostic line if the control ever fails on this probe.
    /// </summary>
    string SourceName { get; }

    /// <summary>
    /// Marks the probe used as the control's own identity check (spec: "the identity probe must return
    /// non-zero" for the operator's own account, or every indicator on the page degrades to «Невідомо»).
    /// Exactly one registered probe sets this true — <c>OpenIddictSubjectEmptinessProbe</c> (Platform):
    /// every signed-in operator holds at least one OpenIddict token, so it is the one source guaranteed
    /// non-zero for the account running the check, independent of what else the operator has done.
    /// </summary>
    bool IsIdentitySignal => false;

    Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}
