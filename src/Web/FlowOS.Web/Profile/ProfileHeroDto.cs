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
    // The account's real discipline-element blend (element → normalized weight) — drives the nebula aura
    // HUE (#2063). Empty when no discipline carries an element. PrimaryElement = the blend's dominant.
    IReadOnlyDictionary<string, double> AuraWeights,
    bool IsHost,
    string? Slug);
