// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Relationships;

/// <summary>The addresses of the «Шукаю» form (D52-X63): a space's link carries the space as a hint, a teacher's names the teacher as the addressee.
/// A redirect writes the Cyrillic segment escaped; the router matches either spelling.</summary>
internal static class SeekRoutes
{
    public const string Segment = "шукаю";

    // «Мої запити» (MySeekRequests, #12147): the student's own requests, entered from «Усе про навчання».
    public const string MyRequestsPath = "/me/requests";

    // #13062: «Створити» of «Мої запити» opens the form as a sheet of that page — the sheet is a URL place, as `?request=`.
    public const string MyRequestsNewPath = MyRequestsPath + "?new=1";

    public static readonly string EscapedSegment = Uri.EscapeDataString(Segment);

    public static string SpacePath(string slug) => $"/s/{Uri.EscapeDataString(slug)}/{EscapedSegment}";

    public static string TeacherPath(string slug) => $"/p/{Uri.EscapeDataString(slug)}/{EscapedSegment}";

    /// <summary>The general form (board SeekFormGeneral, D52-X63p): no space and no teacher.</summary>
    public static readonly string GeneralPath = "/" + EscapedSegment;

    // The public «Попит» (#12147 layer 14): the list of cities, and a city's page under its Ukrainian name («/попит/київ»).
    public const string DemandSegment = "попит";

    public static readonly string DemandPath = "/" + Uri.EscapeDataString(DemandSegment);

    public static string DemandCityPath(string citySegment) => $"{DemandPath}/{Uri.EscapeDataString(citySegment)}";

    // The teacher's own «Попит поруч» (D52-X63e), entered from «Усе про викладання».
    public const string TeacherDemandPath = "/practitioner/demand";

    // The public «Простори шукають викладачів» (#12156 layer 6, boards SpaceSeekPublic): one page, filtered by `?city=` and `?d=`.
    public const string TeacherSeekSegment = "шукають-викладачів";

    public static readonly string TeacherSeekPath = "/" + Uri.EscapeDataString(TeacherSeekSegment);

    // The public «Шукають зал» (#12320 layer 8, boards HallDemandPublic): teachers' open hall requests WITHOUT names, one page filtered by `?city=` and `?district=`.
    public const string HallDemandSegment = "шукають-зал";

    public static readonly string HallDemandPath = "/" + Uri.EscapeDataString(HallDemandSegment);

    public static string PathOf(SeekTargetKind kind, string slug) => kind switch
    {
        SeekTargetKind.Teacher => TeacherPath(slug),
        SeekTargetKind.General => GeneralPath,
        _ => SpacePath(slug),
    };
}
