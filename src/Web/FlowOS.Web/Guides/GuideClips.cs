// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Guides;

/// <summary>
/// The how-to clips a guide may embed with <c>:::video</c> (#12020): each is <c>wwwroot/media/guides/{clip}.mp4</c> (4:5, 720×900, H.264, no sound, <c>+faststart</c>, built by the marketing video tooling's
/// <c>web</c> format) and its poster <c>{clip}.jpg</c>, the first frame. A guide naming a clip that is not here fails to parse, so a page never points at a file that was not shipped.
/// </summary>
public static class GuideClips
{
    public static readonly IReadOnlySet<string> Known = new HashSet<string>(StringComparer.Ordinal)
    {
        "g1-guest-books",
        "h1-add-space",
        "h2-rental-rules",
        "h2-confirm-request",
        "t2-create-class",
        "t2-share-class",
        "t3-create-series",
        "t6-invite-student",
        "h3-sell-membership",
        "h3-record-payment",
        "h4-add-instructor",
        "s1-student-books",
    };

    public static string Video(string clip) => $"/media/guides/{clip}.mp4";

    public static string Poster(string clip) => $"/media/guides/{clip}.jpg";
}
