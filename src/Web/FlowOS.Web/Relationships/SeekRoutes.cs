// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Relationships;

/// <summary>The addresses of the «Шукаю» form (D52-X63): a space's link carries the space as a hint, a teacher's names the teacher as the addressee.
/// A redirect writes the Cyrillic segment escaped; the router matches either spelling.</summary>
internal static class SeekRoutes
{
    public const string Segment = "шукаю";

    // «Мої запити» (MySeekRequests, #12147): the student's own requests, entered from «Усе про навчання».
    public const string MyRequestsPath = "/me/requests";

    public static readonly string EscapedSegment = Uri.EscapeDataString(Segment);

    public static string SpacePath(string slug) => $"/s/{Uri.EscapeDataString(slug)}/{EscapedSegment}";

    public static string TeacherPath(string slug) => $"/p/{Uri.EscapeDataString(slug)}/{EscapedSegment}";

    public static string PathOf(SeekTargetKind kind, string slug) => kind == SeekTargetKind.Teacher ? TeacherPath(slug) : SpacePath(slug);
}
