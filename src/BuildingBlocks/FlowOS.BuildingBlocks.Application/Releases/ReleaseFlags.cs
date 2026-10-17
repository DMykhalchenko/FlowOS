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
    /// <summary>The in-app notifications raised when a release window's changelog is published
    /// (<c>ReleaseNotePublished</c>): the role-scoped "what's new" note (#6976 slice 2) AND the feedback
    /// submitter's "your reported issue shipped" note (#6977 released leg). The publication half (#6976 slice 1)
    /// is unconditional and observable on the What's New page; this flag gates only the HANDLERS that fan the
    /// event out to users. Both are release-triggered user-facing notifications off one event sharing one
    /// readiness condition, so they merge dark together and the weekly window can promote <c>main</c> without a
    /// half-built notification reaching real tenants, until the end-to-end window is verified on staging and the
    /// owner flips it on.</summary>
    public static readonly ReleaseFlag ReleaseNotifications = new(
        name: "Release.Delivery.ReleaseNotifications",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 1, 31),
        purpose: "In-app notifications on release-window publication: role-scoped what's-new (#6976) and the "
            + "feedback submitter released note (#6977). Dark until the end-to-end weekly window is verified on staging.");

    /// <summary>Every declared release flag. The lifecycle guards (owner/name/deadline/uniqueness) run
    /// over this collection, so a newly declared flag must be added here to be governed.</summary>
    public static readonly ReleaseFlag BookingEmbedWidget = new(
        name: "Release.Booking.EmbedWidget",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 1, 31),
        purpose: "The embeddable booking widget's framed page /embed/s/{slug} (ADR-0024, #7250). Dark — the frame is "
            + "refused for every studio — until the loader script (#7251) exists and the flow is verified from a cross-site page.");

    /// <summary>The five-step event wizard that replaces the flat create form «Нове заняття» (D13-W1…W5 = DEC-204, #7317). It is built in slices —
    /// the shell, then the rows of each step — and each slice merges dark: a half-built wizard must never replace a working form in front of a
    /// studio. Flipped on by the owner once all five steps and the edit overview are done and verified on staging with the real action; the
    /// flat form is then deleted with this flag.</summary>
    public static readonly ReleaseFlag SchedulingEventWizard = new(
        name: "Release.Scheduling.EventWizard",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 1, 31),
        purpose: "The five-step event wizard (#7317, D13-W1…W5) in place of the flat create form. Dark until all five steps are built and "
            + "the create flow is verified on staging with the real action; then the flat form goes with the flag.");

    public static readonly IReadOnlyList<ReleaseFlag> All = [ReleaseNotifications, BookingEmbedWidget, SchedulingEventWizard];
}
