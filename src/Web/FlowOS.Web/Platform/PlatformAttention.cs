// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Platform;

public enum AttentionKind { PrivacyRequests, DeliveryFailures, StuckOutbox, SuspendedSpaces, Feedback, Leads }

/// <summary>How the row's dot is drawn: red for what has a legal term or already failed to reach a person, amber for a state to look at,
/// green for what simply waits for an answer, hollow for a count that could not be made.</summary>
public enum AttentionTone { Red, Amber, Green, Unknown }

/// <summary>One row of «Потребує уваги». It carries a count and where to go — never a name, a phone or an address of a person
/// (DoD of #7553: no row names a person).</summary>
public sealed record AttentionRow(AttentionKind Kind, bool Known, int Count, int Overdue, bool IsLowerBound, string Href)
{
    public AttentionTone Tone => Kind switch
    {
        _ when !Known => AttentionTone.Unknown,
        AttentionKind.PrivacyRequests => Overdue > 0 ? AttentionTone.Red : AttentionTone.Amber,
        AttentionKind.DeliveryFailures => AttentionTone.Red,
        AttentionKind.StuckOutbox or AttentionKind.SuspendedSpaces => AttentionTone.Amber,
        _ => AttentionTone.Green,
    };
}

/// <summary>
/// #7553 / D34-O1 — the list of what waits for the operator, ordered by term and harm: legal terms, then failures to reach a person,
/// then the state of spaces, then feedback and leads. A queue that is known to be empty is not a row; one that could not be counted
/// IS a row (unknown is not zero); one still loading (<c>null</c>) is not yet anything.
/// </summary>
public static class PlatformAttention
{
    public static IReadOnlyList<AttentionRow> Build(
        PlatformQueueCount? privacy, OperabilitySection<int>? delivery, PlatformQueueCount? outbox,
        OperabilitySection<int>? spaces, PlatformQueueCount? feedback, PlatformQueueCount? leads)
    {
        var rows = new List<AttentionRow?>
        {
            FromQueue(AttentionKind.PrivacyRequests, privacy, "/platform/privacy-requests"),
            FromSection(AttentionKind.DeliveryFailures, delivery, "/platform/notifications"),
            FromQueue(AttentionKind.StuckOutbox, outbox, "/platform/outbox"),
            FromSection(AttentionKind.SuspendedSpaces, spaces, "/platform/studios"),
            FromQueue(AttentionKind.Feedback, feedback, "/platform/feedback"),
            FromQueue(AttentionKind.Leads, leads, "/platform/conversion-leads"),
        };

        return [.. rows.OfType<AttentionRow>()];
    }

    private static AttentionRow? FromQueue(AttentionKind kind, PlatformQueueCount? count, string href) => count switch
    {
        null => null,
        { IsKnown: false } => new AttentionRow(kind, false, 0, 0, false, href),
        { Open: > 0 } known => new AttentionRow(kind, true, known.Open!.Value, known.Overdue ?? 0, known.IsLowerBound, href),
        _ => null,
    };

    private static AttentionRow? FromSection(AttentionKind kind, OperabilitySection<int>? section, string href) => section switch
    {
        null => null,
        { Known: false } => new AttentionRow(kind, false, 0, 0, false, href),
        { Value: > 0 } known => new AttentionRow(kind, true, known.Value, 0, false, href),
        _ => null,
    };
}
