// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Practitioner;

/// <summary>
/// The reason code a PRACTITIONER's «Завершити» sends (board Collaborations draws no reason field, #9444).
/// </summary>
/// <remarks>
/// <c>StudioCollaboration.End</c> stores an opaque code on <c>CollaborationEnded</c> and nothing reads it back, so the
/// code records only WHO left; the old free-text field is gone with the board that drew it. Append-only like its
/// studio-side sibling <c>StudioCollaborationEndReasons</c>.
/// </remarks>
internal static class PractitionerCollaborationEndReasons
{
    internal const string ByPractitioner = "collaboration_end.by_practitioner";
}
