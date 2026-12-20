// SPDX-License-Identifier: Apache-2.0
using FlowOS.Tests.Architecture.Web;
namespace FlowOS.Tests.Architecture;

// DEC-123 point 6 (docs/domain/decision-log.md) — a guardrail shipped WITH #4953, not deferred with the
// rest of the channel-right delivery mechanism (#5329).
//
// UPDATED BY #5329 (2026-09-07): the precondition this guard's original comment described — "no
// persisted revoked state AND no consumer" — no longer holds in full. TeacherStudentEdge now persists
// IsChannelOpen (set by the idempotent RevokeChannel(), read by GetTeachersWithOpenChannelForStudentAsync
// and rendered live at /me/settings's «Доступ вчителів» category), so the first half of the precondition
// is gone. The second half is NOT: both TeacherEdgeEstablished and RelationshipChannelRevoked still have
// zero consumers anywhere in src/ (re-measured 2026-09-07, same method as DEC-123 point 2 — grepped
// uncapped, controlled against a bogus symbol returning 0). #5329 took DEC-123 point 3's own escape
// hatch for the consumer half rather than inventing one: no platform-scoped (TenantId-less) delivery
// channel exists for a narrow consumer to act through — the Notifications module's own
// RequestNotificationCommand is tenant-scoped end to end, and building a platform-scoped delivery
// pipeline now would be exactly the "disproportionate, separate feature" DEC-123 point 3 already named,
// not a wiring gap this issue could close narrowly. The minimal contract a future consumer must honor is
// recorded as DEC-124 instead of guessed at here.
//
// So the assertion below stays exactly as strict as before — arguably more load-bearing now, since a
// persisted, readable channel-right state makes it easier (not harder) for a future author to reach for
// TeacherStudentEdge from outside Relationships and assume reading IsChannelOpen once is "checking
// channel-right" without also being the sanctioned, gated consumer DEC-124 describes.
//
// A handler that reacts to TeacherEdgeEstablished/RelationshipChannelRevoked to decide whether to
// deliver a notification, written by someone who never reads #4953, DEC-123 or DEC-124, would either
// read nothing meaningful or silently skip the channel-right check it thinks it is performing. This
// guard keeps that reservation exclusive to the Relationships module (the shape every existing
// cross-module BookingConfirmed-style consumer in this repo actually takes — see
// AddEventParticipantOnVenuelessBookingConfirmedHandler in src/Web/FlowOS.Web/Relationships/) until a
// real, sanctioned consumer ships against DEC-124's contract.
//
// Shipping that consumer is NOT a reason to delete this test — it is the reason to teach it about the
// sanctioned consumer specifically (name it, the way OrphanedHandlerGuardTests names its allowlist
// entries), so the guard keeps meaning what it says for every consumer written after that one.
public sealed class TeacherEdgeDeliveryReadGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly string RelationshipsModulePrefix =
        Path.Combine("src", "Modules", "Relationships") + Path.DirectorySeparatorChar;

    // typeof(FlowOS.Modules.Relationships.Domain.Events.TeacherEdgeEstablished).FullName / the
    // RelationshipChannelRevoked twin — the two events an IOutboxEventHandler.EventType would match to
    // consume either. Matched as plain substrings of the fully-qualified type name so both the
    // typeof(...).FullName! idiom every existing consumer in this repo uses AND a hypothetical bare
    // string literal are caught.
    private static readonly string[] GatedEventTypeNames =
    [
        "FlowOS.Modules.Relationships.Domain.Events.TeacherEdgeEstablished",
        "FlowOS.Modules.Relationships.Domain.Events.RelationshipChannelRevoked",
    ];

    [Fact]
    public void NoConsumerOutsideRelationshipsReadsTheEdgeForDelivery()
    {
        var srcRoot = Path.Combine(RepoRoot, "src");

        var offenders = WebSources
            .Enumerate(srcRoot, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => !WebSources.Relative(RepoRoot, f).StartsWith(RelationshipsModulePrefix, StringComparison.Ordinal))
            .Select(f => (File: f, Text: File.ReadAllText(f)))
            .Where(t => GatedEventTypeNames.Any(name => t.Text.Contains(name, StringComparison.Ordinal)))
            .Select(t => WebSources.Relative(RepoRoot, t.File))
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "A consumer outside the Relationships module reacts to TeacherEdgeEstablished/"
            + "RelationshipChannelRevoked — DEC-123 point 6 (docs/domain/decision-log.md) reserves this "
            + "for the sanctioned notification consumer #5329 ships alongside a PERSISTED channel-right "
            + "state on TeacherStudentEdge. If this file IS that consumer, add it to the allowlist below "
            + "with #5329 named as the tracking issue and confirm TeacherStudentEdge now persists the "
            + "revoked state it reads before merging — do not simply delete this test.\n  "
            + string.Join("\n  ", offenders));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
