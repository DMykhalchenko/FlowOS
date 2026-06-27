namespace FlowOS.Web.Profile;

// Composition-root read model for the unified Profile hero (#1753/#1754). Carries RAW numbers —
// the UI owns Ukrainian pluralization of PracticeYears ("практикує N років") and ClassCount.
public sealed record ProfileHeroDto(
    string DisplayName,
    string? Location,
    int? PracticeYears,
    int ClassCount,
    bool ShowPracticeTime,
    bool ShowGallery,
    IReadOnlyList<string> GalleryRefs,
    string? AvatarRef,
    IReadOnlyList<string> DisciplineNames,
    string PrimaryElement,
    bool IsHost,
    string? Slug);
