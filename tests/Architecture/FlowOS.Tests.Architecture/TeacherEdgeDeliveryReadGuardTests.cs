// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Tests.Architecture;

// DEC-123 point 6 (docs/domain/decision-log.md) — a guardrail shipped WITH #4953, not deferred with the
// rest of the channel-right delivery mechanism (#5329).
//
// TeacherStudentEdge.RevokeChannel() raises RelationshipChannelRevoked over NO PERSISTED STATE — the
// aggregate holds exactly Id/TeacherId/StudentId/IsTrusted/EstablishedAt, so nothing today can answer
// "does this teacher still have channel-right for this student?" A handler that reacts to
// TeacherEdgeEstablished/RelationshipChannelRevoked to decide whether to deliver a notification, written
// by someone who never reads #4953 or DEC-123, would either read nothing meaningful or silently skip the
// channel-right check it thinks it is performing. Zero such consumers exist today — both events have zero
// consumers anywhere in src/ (measured 2026-09-07, DEC-123 point 2) — and this guard keeps it that way for
// any consumer living OUTSIDE the Relationships module (the shape every existing cross-module
// BookingConfirmed-style consumer in this repo actually takes — see
// AddEventParticipantOnVenuelessBookingConfirmedHandler in src/Web/FlowOS.Web/Relationships/) until #5329
// ships both the persisted state and a real, sanctioned consumer.
//
// #5329 shipping is NOT a reason to delete this test — it is the reason to teach it about the sanctioned
// consumer specifically (name it, the way OrphanedHandlerGuardTests names its allowlist entries), so the
// guard keeps meaning what it says for every consumer written after that one.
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

        var offenders = Directory
            .EnumerateFiles(srcRoot, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => !Path.GetRelativePath(RepoRoot, f).StartsWith(RelationshipsModulePrefix, StringComparison.Ordinal))
            .Select(f => (File: f, Text: File.ReadAllText(f)))
            .Where(t => GatedEventTypeNames.Any(name => t.Text.Contains(name, StringComparison.Ordinal)))
            .Select(t => Path.GetRelativePath(RepoRoot, t.File))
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
