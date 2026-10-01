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

    // #6764 — faces and photos for the people the demo seed gained after the studio hosts: teachers who
    // collaborate with a studio, teachers who rent its hall, one with no studio, and students. Each
    // list is indexed by the person, so the same face never stands for two accounts on one feed.
    internal static readonly string[] CollaboratorAvatars = ["collab-1.jpg", "collab-2.jpg", "collab-3.jpg", "collab-4.jpg"];
    internal static readonly string[] RenterAvatars = ["renter-1.jpg", "renter-2.jpg", "renter-3.jpg"];
    internal static readonly string[] SoloTeacherAvatars = ["solo-1.jpg"];
    internal static readonly string[] StudentAvatars =
        ["student-1.jpg", "student-2.jpg", "student-3.jpg", "student-4.jpg", "student-5.jpg"];

    // Practice and class photos for teacher galleries, dealt out in slices so neighbours differ.
    internal static readonly string[] GalleryPhotos =
        Enumerable.Range(1, 17).Select(i => $"gallery-{i}.jpg").ToArray();

    internal static readonly string[] ClassCovers = Enumerable.Range(1, 6).Select(i => $"cover-{i}.jpg").ToArray();

    internal static string[] GallerySlice(int person, int count) =>
        Enumerable.Range(0, count).Select(i => GalleryPhotos[(person * count + i) % GalleryPhotos.Length]).ToArray();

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
