namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Ratchet guards for four design rules (D44-A3, DEC-345 item 3). Each rule has a per-file
/// baseline of the violations that exist today. A file may not exceed its baseline and a file
/// absent from the baseline may have none; when a count FALLS the baseline must be lowered in the
/// same change, so the number can only ever go down.
///
/// Scope: every <c>*.razor.css</c> under Components and the top-level <c>wwwroot/css/*.css</c>.
/// Rules (canon: docs/ui/redesign/decisions-D44-delivery-process.md §A3, decisions-D45-validation.md):
///  - a disabled control is expressed by state, not by <c>cursor: not-allowed</c>;
///  - <c>outline: none</c> is allowed only on a <c>:focus-visible</c> rule that supplies its own ring;
///  - easing is a <c>--ease-*</c> token, not a literal <c>cubic-bezier()</c>;
///  - colour is a token, not a hex / rgb / hsl literal.
/// </summary>
public sealed class DesignRuleRatchetGuardTests
{
    private static readonly string Root = FindRepoRoot();

    private static readonly string WebRoot = Path.Combine(Root, "src", "Web", "FlowOS.Web");

    // Per-file baselines. Remove an entry when its count reaches zero; never add or raise one.
    private static readonly IReadOnlyDictionary<string, int> NotAllowedBaseline = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["src/Web/FlowOS.Web/Components/Pages/Notifications/NotificationsPage.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Pages/Platform/Practitioners/CatalogueHideSheet.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Pages/Platform/Users/AccountControlSheet.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Pages/Platform/Users/MergeAccountsSheet.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Pages/Platform/Users/ReleaseEmptyDuplicateSheet.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Pages/Platform/Users/TelegramBindingRevokeSheet.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Pages/Practitioner/CollaborationsPage.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Pages/Public/BookingPage.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Pages/Public/MembershipPurchasePage.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/AddressMapPicker.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/CookieConsent.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/DisciplineMultiSelect.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/FlowLineField.razor.css"] = 2,
        ["src/Web/FlowOS.Web/Components/Shared/FlowSegmented.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/FlowTextarea.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/FlowUpload.razor.css"] = 2,
        ["src/Web/FlowOS.Web/Components/Shared/Gallery.razor.css"] = 2,
        ["src/Web/FlowOS.Web/Components/Shared/OgImagePicker.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/Settings/NotificationsSettingsBody.razor.css"] = 3,
        ["src/Web/FlowOS.Web/Components/Shared/Settings/PaymentsSettingsBody.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/Settings/PrivacySettingsBody.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/Settings/StoredPaymentMethodsBody.razor.css"] = 1,
        ["src/Web/FlowOS.Web/wwwroot/css/app.css"] = 6,
    };

    private static readonly IReadOnlyDictionary<string, int> OutlineBaseline = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["src/Web/FlowOS.Web/Components/Pages/Embed/BookingWidgetPage.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Pages/Feedback/MeFeedbackPage.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Pages/Onboarding/HostOnboardingPage.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Pages/Platform/Billing/SubscriptionActionSheet.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Pages/Platform/Studios/StudioStatusSheet.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Pages/Practitioner/CollaborationsPage.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Pages/Practitioner/VenuesPage.razor.css"] = 2,
        ["src/Web/FlowOS.Web/Components/Pages/Public/ConversionFormPage.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Pages/Public/FeedbackPage.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Pages/Student/FeedPage.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Pages/Student/TrustReflectionPage.razor.css"] = 2,
        ["src/Web/FlowOS.Web/Components/Shared/BookingDetail.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/CrmClientDetail.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/DisciplineMultiSelect.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/EventDetail.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/FlowDateTimeField.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/FlowHeaderSearch.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/FlowLineField.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/FlowRing.razor.css"] = 2,
        ["src/Web/FlowOS.Web/Components/Shared/FlowSheetPanel.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/FlowTextarea.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/FlowUpload.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/LauncherSheet.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/MembershipDetail.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/SlotDetail.razor.css"] = 1,
        ["src/Web/FlowOS.Web/wwwroot/css/app.css"] = 3,
    };

    private static readonly IReadOnlyDictionary<string, int> BezierBaseline = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["src/Web/FlowOS.Web/Components/Pages/Home.razor.css"] = 3,
        ["src/Web/FlowOS.Web/Components/Shared/FlowLineField.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/FlowMasterDetail.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/FlowRing.razor.css"] = 2,
        ["src/Web/FlowOS.Web/Components/Shared/FlowSegmented.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/FlowSheetPanel.razor.css"] = 2,
        ["src/Web/FlowOS.Web/Components/Shared/FlowTextarea.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/LauncherSheet.razor.css"] = 2,
        ["src/Web/FlowOS.Web/Components/Shared/Settings/StudioSettingsBody.razor.css"] = 1,
        ["src/Web/FlowOS.Web/wwwroot/css/app.css"] = 2,
    };

    private static readonly IReadOnlyDictionary<string, int> ColorBaseline = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["src/Web/FlowOS.Web/Components/Layout/AccountLayout.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Pages/Account/ForgotPasswordPage.razor.css"] = 10,
        ["src/Web/FlowOS.Web/Components/Pages/Account/ResetPasswordPage.razor.css"] = 9,
        ["src/Web/FlowOS.Web/Components/Pages/Account/SignInPage.razor.css"] = 9,
        ["src/Web/FlowOS.Web/Components/Pages/Account/SignOutPage.razor.css"] = 2,
        ["src/Web/FlowOS.Web/Components/Pages/Account/TelegramSignInWaitingPage.razor.css"] = 6,
        ["src/Web/FlowOS.Web/Components/Pages/Account/TenantUnavailablePage.razor.css"] = 2,
        ["src/Web/FlowOS.Web/Components/Pages/Account/VerifyEmailPage.razor.css"] = 8,
        ["src/Web/FlowOS.Web/Components/Pages/Admin/Content/EditContentPage.razor.css"] = 3,
        ["src/Web/FlowOS.Web/Components/Pages/Embed/BookingWidgetPage.razor.css"] = 3,
        ["src/Web/FlowOS.Web/Components/Pages/Errors/ForbiddenPage.razor.css"] = 6,
        ["src/Web/FlowOS.Web/Components/Pages/Errors/NotFoundPage.razor.css"] = 6,
        ["src/Web/FlowOS.Web/Components/Pages/Errors/ServerErrorPage.razor.css"] = 6,
        ["src/Web/FlowOS.Web/Components/Pages/Notifications/NotificationsPage.razor.css"] = 18,
        ["src/Web/FlowOS.Web/Components/Pages/Onboarding/HostOnboardingPage.razor.css"] = 11,
        ["src/Web/FlowOS.Web/Components/Pages/Practitioner/CollaborationsPage.razor.css"] = 34,
        ["src/Web/FlowOS.Web/Components/Pages/Practitioner/CreateVenuelessEventPage.razor.css"] = 9,
        ["src/Web/FlowOS.Web/Components/Pages/Practitioner/FindSpacePage.razor.css"] = 17,
        ["src/Web/FlowOS.Web/Components/Pages/Practitioner/ProposeHostLeasePage.razor.css"] = 5,
        ["src/Web/FlowOS.Web/Components/Pages/Practitioner/RentChargesPage.razor.css"] = 8,
        ["src/Web/FlowOS.Web/Components/Pages/Practitioner/SchedulePage.razor.css"] = 8,
        ["src/Web/FlowOS.Web/Components/Pages/Practitioner/VenuesPage.razor.css"] = 2,
        ["src/Web/FlowOS.Web/Components/Pages/Public/BookingPage.razor.css"] = 47,
        ["src/Web/FlowOS.Web/Components/Pages/Public/MembershipPurchasePage.razor.css"] = 27,
        ["src/Web/FlowOS.Web/Components/Pages/Public/PlatformContentPublicPage.razor.css"] = 15,
        ["src/Web/FlowOS.Web/Components/Pages/Public/PractitionerPublicProfilePage.razor.css"] = 18,
        ["src/Web/FlowOS.Web/Components/Pages/Public/PublicContentPage.razor.css"] = 17,
        ["src/Web/FlowOS.Web/Components/Pages/Public/StudioClassesPage.razor.css"] = 58,
        ["src/Web/FlowOS.Web/Components/Pages/Public/StudioPublicHomePage.razor.css"] = 14,
        ["src/Web/FlowOS.Web/Components/Pages/Public/StudioShopPage.razor.css"] = 14,
        ["src/Web/FlowOS.Web/Components/Pages/Public/VenuelessBookingPage.razor.css"] = 18,
        ["src/Web/FlowOS.Web/Components/Pages/Student/FeedPage.razor.css"] = 4,
        ["src/Web/FlowOS.Web/Components/Shared/AddressMapPicker.razor.css"] = 10,
        ["src/Web/FlowOS.Web/Components/Shared/AuthLangTheme.razor.css"] = 3,
        ["src/Web/FlowOS.Web/Components/Shared/ContentBlockEditor.razor.css"] = 4,
        ["src/Web/FlowOS.Web/Components/Shared/DisciplineMultiSelect.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/EnrollmentDetail.razor.css"] = 4,
        ["src/Web/FlowOS.Web/Components/Shared/FlowAccountMenu.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/FlowCalendar.razor.css"] = 4,
        ["src/Web/FlowOS.Web/Components/Shared/FlowCard.razor.css"] = 8,
        ["src/Web/FlowOS.Web/Components/Shared/FlowDateTimeField.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/FlowDock.razor.css"] = 2,
        ["src/Web/FlowOS.Web/Components/Shared/FlowEventFacts.razor.css"] = 9,
        ["src/Web/FlowOS.Web/Components/Shared/FlowHeaderSearch.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/FlowLanguageSwitcher.razor.css"] = 3,
        ["src/Web/FlowOS.Web/Components/Shared/FlowLineField.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/FlowMasterDetail.razor.css"] = 2,
        ["src/Web/FlowOS.Web/Components/Shared/FlowQrCode.razor.css"] = 2,
        ["src/Web/FlowOS.Web/Components/Shared/FlowRoleBadge.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/FlowSheetPanel.razor.css"] = 2,
        ["src/Web/FlowOS.Web/Components/Shared/FlowSkeleton.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/FlowTextarea.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/FlowThemeSwitch.razor.css"] = 2,
        ["src/Web/FlowOS.Web/Components/Shared/FlowUpload.razor.css"] = 19,
        ["src/Web/FlowOS.Web/Components/Shared/FlowWordmark.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/Gallery.razor.css"] = 19,
        ["src/Web/FlowOS.Web/Components/Shared/HostLeaseDetail.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/LauncherSheet.razor.css"] = 2,
        ["src/Web/FlowOS.Web/Components/Shared/LearningPathEditor.razor.css"] = 4,
        ["src/Web/FlowOS.Web/Components/Shared/OgImagePicker.razor.css"] = 5,
        ["src/Web/FlowOS.Web/Components/Shared/PasskeyPrompt.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/PlaceSuggestField.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/PractitionerDetail.razor.css"] = 2,
        ["src/Web/FlowOS.Web/Components/Shared/Profile.razor.css"] = 8,
        ["src/Web/FlowOS.Web/Components/Shared/PublicClassCapacity.razor.css"] = 5,
        ["src/Web/FlowOS.Web/Components/Shared/PublicClassCard.razor.css"] = 10,
        ["src/Web/FlowOS.Web/Components/Shared/PublicClassPrice.razor.css"] = 2,
        ["src/Web/FlowOS.Web/Components/Shared/SeoPreviewCard.razor.css"] = 2,
        ["src/Web/FlowOS.Web/Components/Shared/Settings/BookingWidgetSettings.razor.css"] = 2,
        ["src/Web/FlowOS.Web/Components/Shared/Settings/InstructorsSettingsBody.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/Settings/MembershipPlansSettingsBody.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/Settings/NewAccountGateBody.razor.css"] = 3,
        ["src/Web/FlowOS.Web/Components/Shared/Settings/NotificationsSettingsBody.razor.css"] = 18,
        ["src/Web/FlowOS.Web/Components/Shared/Settings/PaymentsSettingsBody.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/Settings/PeopleSettingsBody.razor.css"] = 35,
        ["src/Web/FlowOS.Web/Components/Shared/Settings/PrivacySettingsBody.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/Settings/RoomsSettingsBody.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/Settings/ShopSettingsBody.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/Settings/StoredPaymentMethodsBody.razor.css"] = 1,
        ["src/Web/FlowOS.Web/Components/Shared/Settings/StudioSettingsBody.razor.css"] = 2,
        ["src/Web/FlowOS.Web/Components/Shared/Settings/TeacherContactConsent.razor.css"] = 6,
        ["src/Web/FlowOS.Web/Components/Shared/Settings/TenantNotificationDefaultsBody.razor.css"] = 3,
        ["src/Web/FlowOS.Web/wwwroot/css/app.css"] = 82,
    };

    [Fact]
    public void CursorNotAllowed_NeverRisesAboveBaseline() =>
        AssertRatchet("cursor: not-allowed", "D44-A3 / DEC-345", NotAllowedBaseline, c => c.NotAllowed);

    [Fact]
    public void OutlineNone_WithoutFocusVisible_NeverRisesAboveBaseline() =>
        AssertRatchet("outline: none without :focus-visible", "D41 focus / DEC-345", OutlineBaseline, c => c.OutlineNoFocusVisible);

    [Fact]
    public void CubicBezier_OutsideEaseTokens_NeverRisesAboveBaseline() =>
        AssertRatchet("cubic-bezier outside --ease-*", "D44-A3 / DEC-345", BezierBaseline, c => c.BezierOutsideEase);

    [Fact]
    public void ColorLiterals_OutsideTokens_NeverRiseAboveBaseline() =>
        AssertRatchet("hex / rgb / hsl literal outside tokens", "D44-A3 / DEC-345", ColorBaseline, c => c.ColorLiterals);

    [Fact]
    public void AProseMentionOfARule_IsNotABreach()
    {
        var css = "/* never cursor: not-allowed, outline: none or #fff */ .a { color: var(--c); }";

        Assert.Equal(new DesignRuleScanner.Counts(0, 0, 0, 0), DesignRuleScanner.Scan(css));
    }

    [Fact]
    public void RealBreaches_AreStillCounted()
    {
        var css = """
            .a { cursor: not-allowed; outline: none; color: #fff; }
            .b:focus-visible { outline: none; box-shadow: 0 0 0 2px var(--ring); }
            .c { transition: all .2s cubic-bezier(.4,0,.2,1); background: rgba(0,0,0,.5); }
            :root { --ease-out: cubic-bezier(0,0,.2,1); --brand: #123456; }
            """;

        Assert.Equal(new DesignRuleScanner.Counts(1, 1, 1, 2), DesignRuleScanner.Scan(css));
    }

    private static void AssertRatchet(
        string rule,
        string canon,
        IReadOnlyDictionary<string, int> baseline,
        Func<DesignRuleScanner.Counts, int> pick)
    {
        var actual = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var file in StyleFiles())
        {
            var n = pick(DesignRuleScanner.Scan(File.ReadAllText(file)));
            if (n > 0)
                actual[ToRelative(file)] = n;
        }

        var rose = actual
            .Where(kv => kv.Value > baseline.GetValueOrDefault(kv.Key))
            .Select(kv => $"{kv.Key}: {baseline.GetValueOrDefault(kv.Key)} -> {kv.Value}")
            .ToList();

        var fell = baseline
            .Where(kv => actual.GetValueOrDefault(kv.Key) < kv.Value)
            .Select(kv => $"{kv.Key}: {kv.Value} -> {actual.GetValueOrDefault(kv.Key)}")
            .ToList();

        var current = string.Join(Environment.NewLine, actual.Select(kv => $"        [\"{kv.Key}\"] = {kv.Value},"));

        Assert.True(
            rose.Count == 0,
            $"Rule '{rule}' ({canon}) — new violations; fix them, the baseline only shrinks:"
            + $"{Environment.NewLine}{string.Join(Environment.NewLine, rose)}");

        Assert.True(
            fell.Count == 0,
            $"Rule '{rule}' ({canon}) — violations were removed; lower the baseline to the current counts:"
            + $"{Environment.NewLine}{string.Join(Environment.NewLine, fell)}"
            + $"{Environment.NewLine}Current counts:{Environment.NewLine}{current}");
    }

    private static IEnumerable<string> StyleFiles()
    {
        var components = Path.Combine(WebRoot, "Components");
        foreach (var f in Directory.EnumerateFiles(components, "*.razor.css", SearchOption.AllDirectories))
            if (!IsBuildArtifact(f))
                yield return f;

        var shared = Path.Combine(WebRoot, "wwwroot", "css");
        foreach (var f in Directory.EnumerateFiles(shared, "*.css", SearchOption.TopDirectoryOnly))
            yield return f;
    }

    private static bool IsBuildArtifact(string path) =>
        path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
        || path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}");

    private static string ToRelative(string path) =>
        Path.GetRelativePath(Root, path).Replace('\\', '/');

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;
            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }
        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
