// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Practitioner;

/// <summary>
/// The reasons a STUDIO may give for ending a collaboration (#5505).
/// </summary>
/// <remarks>
/// <c>StudioCollaboration.End</c> takes an opaque reason code and stores it on the <c>CollaborationEnded</c>
/// event; nothing reads it back today, so this list is a COPY decision, not a domain one — it exists so a
/// studio owner picks a sentence instead of typing <c>studio.closed</c> into a text box, which is what the
/// practitioner side still asks for (its own canon spec already records that field as a discrepancy).
/// Deliberately a separate list from anything the practitioner side may grow: the two sides leave for
/// different reasons. Codes are append-only — an ended collaboration keeps the code it was ended with.
/// </remarks>
internal static class StudioCollaborationEndReasons
{
    internal const string ByMutualAgreement = "collaboration_end.by_mutual_agreement";
    internal const string NoLongerTeaching = "collaboration_end.no_longer_teaching";
    internal const string ScheduleChanged = "collaboration_end.schedule_changed";
    internal const string Other = "collaboration_end.other";

    internal static readonly IReadOnlyList<string> All =
        [ByMutualAgreement, NoLongerTeaching, ScheduleChanged, Other];
}
