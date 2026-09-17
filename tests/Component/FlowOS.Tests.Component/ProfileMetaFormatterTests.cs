using System.Globalization;
using FlowOS.Web.Profile;
using Microsoft.Extensions.Localization;

namespace FlowOS.Tests.Component;

public sealed class ProfileMetaFormatterTests
{
    // Mirrors the uk resx plural forms so the selection logic can be asserted without the resource host.
    private sealed class StubLocalizer : IStringLocalizer
    {
        private static readonly Dictionary<string, string> Map = new()
        {
            ["ProfileSocial.PracticeYears.One"] = "практикує {0} рік",
            ["ProfileSocial.PracticeYears.Few"] = "практикує {0} роки",
            ["ProfileSocial.PracticeYears.Many"] = "практикує {0} років",
            ["ProfileSocial.Classes.One"] = "{0} заняття",
            ["ProfileSocial.Classes.Few"] = "{0} заняття",
            ["ProfileSocial.Classes.Many"] = "{0} занять",
            ["ProfileSocial.Attended.One"] = "відвідано {0} заняття",
            ["ProfileSocial.Attended.Few"] = "відвідано {0} заняття",
            ["ProfileSocial.Attended.Many"] = "відвідано {0} занять",
            ["Test.Count.One"] = "{0} тест",
            ["Test.Count.Few"] = "{0} тести",
            ["Test.Count.Many"] = "{0} тестів",
        };

        public LocalizedString this[string name] =>
            new(name, Map.TryGetValue(name, out var v) ? v : name, resourceNotFound: false);

        public LocalizedString this[string name, params object[] arguments] =>
            new(name, string.Format(CultureInfo.CurrentCulture, this[name].Value, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }

    private static ProfileHeroDto Hero(
        string? location, int? years, int count, bool showPractice, bool showGallery, bool isHost) =>
        new("Марія", location, null, years, count, showPractice, showGallery,
            GalleryRefs: [], AvatarRef: null, DisciplineNames: ["Hatha"], PrimaryElement: "Water",
            AuraWeights: new Dictionary<string, double> { ["water"] = 1.0 },
            IsHost: isHost, Slug: "maria",
            AttendedEvents: [], TaughtEvents: [], Halls: []);

    private static IDisposable Culture(string name)
    {
        var prev = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        var ci = CultureInfo.GetCultureInfo(name);
        CultureInfo.CurrentCulture = ci;
        CultureInfo.CurrentUICulture = ci;
        return new Restore(prev);
    }

    private sealed class Restore((CultureInfo, CultureInfo) prev) : IDisposable
    {
        public void Dispose() => (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = prev;
    }

    [Theory]
    [InlineData(1, "практикує 1 рік")]
    [InlineData(2, "практикує 2 роки")]
    [InlineData(4, "практикує 4 роки")]
    [InlineData(5, "практикує 5 років")]
    [InlineData(8, "практикує 8 років")]
    [InlineData(11, "практикує 11 років")]
    [InlineData(21, "практикує 21 рік")]
    [InlineData(22, "практикує 22 роки")]
    public void Practitioner_PracticeTime_UsesUkrainianPluralForm(int years, string expected)
    {
        using var _ = Culture("uk");
        var (primary, _) = ProfileMetaFormatter.Build(
            Hero("Київ", years, 0, showPractice: true, showGallery: true, isHost: false),
            ProfileRole.Practitioner, new StubLocalizer());

        Assert.Contains(expected, primary);
    }

    // #2818 — Discover's PractitionerDetail renders the owner-declared experience via YearsOfPractice,
    // which MUST read identically to the unified hero's practice-time (same key, one plural rule).
    [Theory]
    [InlineData(1, "практикує 1 рік")]
    [InlineData(3, "практикує 3 роки")]
    [InlineData(8, "практикує 8 років")]
    public void YearsOfPractice_ReadsIdenticallyToTheHeroPracticeTime(int years, string expected)
    {
        using var _ = Culture("uk");
        Assert.Equal(expected, ProfileMetaFormatter.YearsOfPractice(new StubLocalizer(), years));
    }

    [Fact]
    public void Practitioner_Primary_IsLocationPracticeAndConductedCount()
    {
        using var _ = Culture("uk");
        var (primary, secondary) = ProfileMetaFormatter.Build(
            Hero("Київ", 8, 320, showPractice: true, showGallery: true, isHost: false),
            ProfileRole.Practitioner, new StubLocalizer());

        Assert.Equal(["Київ", "практикує 8 років", "320 занять"], primary);
        Assert.Null(secondary);
    }

    // #5845 — a Host branch here used to relabel the practitioner's own craft-practice years as
    // "хостить N років" ("hosting N years"), which stopped being true the moment #2818 made the
    // underlying number an owner-declared discipline-practice figure rather than a platform-tenure
    // one. There is no separate host-tenure figure, so a Host reads the same honest label as anyone
    // else — the practice-years line does not vary by viewing-angle role.
    [Fact]
    public void Host_UsesTheSamePracticeVerbAsPractitioner_NotAHostingVerb()
    {
        using var _ = Culture("uk");
        var (primary, _) = ProfileMetaFormatter.Build(
            Hero("Київ", 3, 12, showPractice: true, showGallery: true, isHost: true),
            ProfileRole.Host, new StubLocalizer());

        Assert.Contains("практикує 3 роки", primary);
        Assert.DoesNotContain("хостить 3 роки", primary);
    }

    [Fact]
    public void Student_PutsAttendedCountOnSecondLine_AndOmitsClassesFromPrimary()
    {
        using var _ = Culture("uk");
        var (primary, secondary) = ProfileMetaFormatter.Build(
            Hero("Львів", 2, 86, showPractice: true, showGallery: false, isHost: false),
            ProfileRole.Student, new StubLocalizer());

        Assert.Equal(["Львів", "практикує 2 роки"], primary);
        Assert.Equal("відвідано 86 занять", secondary);
    }

    [Fact]
    public void OmitsPracticeTime_WhenLessThanAYear()
    {
        using var _ = Culture("uk");
        var (primary, _) = ProfileMetaFormatter.Build(
            Hero("Київ", 0, 5, showPractice: true, showGallery: true, isHost: false),
            ProfileRole.Practitioner, new StubLocalizer());

        Assert.Equal(["Київ", "5 занять"], primary);
        Assert.DoesNotContain("практикує", string.Join(" ", primary));
    }

    [Fact]
    public void OmitsLocation_WhenMissing()
    {
        using var _ = Culture("uk");
        var (primary, _) = ProfileMetaFormatter.Build(
            Hero(null, 8, 10, showPractice: true, showGallery: true, isHost: false),
            ProfileRole.Practitioner, new StubLocalizer());

        Assert.Equal(["практикує 8 років", "10 занять"], primary);
    }

    // #4498 — Plural was made public so a surface other than the profile hero (the trust ledger's act
    // count and act-history label) can reuse the one Slavic three-form rule instead of adding a second
    // copy. This guards the public entry point directly, independent of Build/YearsOfPractice/ClassCount.
    [Theory]
    [InlineData(1, "1 тест")]
    [InlineData(3, "3 тести")]
    [InlineData(5, "5 тестів")]
    public void Plural_IsAPublicEntryPointForAnyKeyPrefix(int n, string expected)
    {
        using var _ = Culture("uk");
        Assert.Equal(expected, ProfileMetaFormatter.Plural(new StubLocalizer(), "Test.Count", n));
    }
}
