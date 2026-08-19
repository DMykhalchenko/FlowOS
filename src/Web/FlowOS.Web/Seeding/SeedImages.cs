// SPDX-License-Identifier: Apache-2.0
using FlowOS.Media;

namespace FlowOS.Web.Seeding;

// Demo seed images (teacher avatars + hall photos), shipped as content under Seeding/SeedAssets and
// read at AppContext.BaseDirectory. Returns null when an asset is absent so a deploy without them
// degrades to no image rather than failing the seed.
internal static class SeedImages
{
    private static readonly string Dir = Path.Combine(AppContext.BaseDirectory, "Seeding", "SeedAssets");

    // Cycled across the seeded studios (more studios than images → wrap).
    internal static readonly string[] TeacherAvatars = ["instructor-1.jpg", "instructor-2.jpeg", "instructor-3.png"];
    internal static readonly string[] HallPhotos = ["zal-1.jpg", "zal-2.jpg", "zal-3.jpg", "zal-4.jpg", "zal-5.jpeg", "zal-6.png"];

    // #4094 — mark only (no wordmark slot yet), pre-squared and alpha-trimmed to a transparent
    // ground per docs/ui/pages/s/[Slug]/spec.md's "mask is a MASK, not a crop" rule: FlowUpload's own
    // CropShape.Square always stores square bytes, so a seed bypassing that upload path must match it.
    internal const string SyntezLogo = "syntez-logo.png";

    internal static MediaContent? Read(string fileName)
    {
        var path = Path.Combine(Dir, fileName);
        if (!File.Exists(path))
            return null;
        return new MediaContent(File.ReadAllBytes(path), ContentType(fileName));
    }

    private static string ContentType(string fileName) =>
        Path.GetExtension(fileName).Equals(".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/jpeg";
}
