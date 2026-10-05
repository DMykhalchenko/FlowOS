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
    /// <summary>#6976 slice 2 — the role-scoped in-app notification raised when a release window's changelog
    /// is published (<c>ReleaseNotePublished</c>). The publication half (#6976 slice 1) is unconditional and
    /// observable on the What's New page; this flag gates only the HANDLER that fans the event out to users,
    /// so the behaviour merges dark and the weekly window can promote <c>main</c> without a half-built
    /// notification reaching real tenants, until the end-to-end window is verified on staging and the owner
    /// flips it on.</summary>
    public static readonly ReleaseFlag ReleaseNotifications = new(
        name: "Release.Delivery.ReleaseNotifications",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 1, 31),
        purpose: "Role-scoped in-app notification on release-window publication (#6976). Dark until the "
            + "end-to-end weekly window is verified on staging.");

    /// <summary>Every declared release flag. The lifecycle guards (owner/name/deadline/uniqueness) run
    /// over this collection, so a newly declared flag must be added here to be governed.</summary>
    public static readonly IReadOnlyList<ReleaseFlag> All = [ReleaseNotifications];
}
