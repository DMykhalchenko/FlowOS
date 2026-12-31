// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture;

/// <summary>
/// #8602 — the rule «Web depends on module contracts, not module internals» (docs/architecture/solution-structure.md)
/// has one recorded exception: a Web class may name a module's DbContext when it is a backfill, seeder or purge that
/// runs outside a request, a recipient resolver or per-operation client that resolves it from a child scope, or a
/// feed source. Those files are listed here, measured on main; the list is the allowlist and it shrinks. A NEW file
/// naming a module DbContext fails until it goes behind a module contract — or is added here with the reason in the PR.
/// The composition root (registration and health checks) is not a user of the type and is exempt by name.
/// </summary>
public sealed class WebModuleDbContextAllowlistGuardTests
{
    private static readonly Regex ModuleDbContext = new(@"\b[A-Z][A-Za-z]+DbContext\b", RegexOptions.Compiled);

    private static readonly HashSet<string> CompositionRoot = new(StringComparer.Ordinal)
    {
        "Program.cs",
        "HostWebExtensions.cs",
        "Telegram/TelegramWebExtensions.cs",
        "Billing/BillingWebExtensions.cs",
    };

    private static readonly HashSet<string> Allowlist = new(StringComparer.Ordinal)
    {
        "Account/PersonalInfoIdentityClient.cs",
        "Billing/SigningClient.cs",
        "Billing/SubscriptionAdminClient.cs",
        "Billing/SubscriptionBillingClient.cs",
        "Components/Shared/Settings/SubscriptionSettingsBody.razor",
        "CRM/ClientAccountPhoneBackfillJob.cs",
        "CRM/ClientOriginBackfillJob.cs",
        "CRM/CrmAdminClient.cs",
        "CRM/CrmClientPhoneNormalization.cs",
        "Feed/DefaultActiveFeedStore.cs",
        "Feed/FollowedPeopleFeedSource.cs",
        "Feed/HostCommitmentFeedSource.cs",
        "Feed/TeacherCommitmentFeedSource.cs",
        "Feed/TrustReflectionFeedSource.cs",
        "Hiding/HidingProjectionSeeder.cs",
        "Hiding/HidingWebExtensions.cs", // start-up seeding, outside a request (#13911)
        "LearningPaths/LearningPathClient.cs",
        "Leasing/RentChargeOnRentedOccurrenceHandlers.cs",
        "Legal/LegalVersionAnnouncedRecipientResolver.cs",
        "Legal/LegalWebExtensions.cs", // start-up seeding, outside a request (#13911)
        "Media/PublicPagePhotoRepublisher.cs",
        "MigrationHistoryBackfill.cs",
        "Payments/MembershipGrantOnSettlementHandler.cs",
        "Platform/MetricsAdminClient.cs",
        "Platform/PlatformRolesAdminClient.cs",
        "Platform/ReleaseAudienceRecipientResolver.cs",
        "Practitioner/IPractitionerGoogleCalendarClient.cs",
        "Privacy/BeginDataExportPackageAssemblyHandler.cs",
        "Privacy/DataExportPackageAssembler.cs",
        "Privacy/PersonalDataProjectionBackfillJob.cs",
        "ProCutoverGrandfatherBackfill.cs",
        "Scheduling/ConfidentialClassStamper.cs",
        "Scheduling/ConfidentialDefaultBackfillWorker.cs",
        "Scheduling/OccurrenceRelationRebuilder.cs",
        "Seeding/DemoPeople.cs",
        "Seeding/StandGenerationPurge.cs",
        "Studios/HostProvisioning.cs",
    };

    [Fact]
    public void AWebFile_NamesAModuleDbContext_OnlyWhenItIsOnTheAllowlist()
    {
        var found = WebFilesNamingADbContext();

        var unlisted = found.Where(f => !Allowlist.Contains(f)).Order().ToList();
        Assert.True(unlisted.Count == 0,
            "These Web files name a module DbContext and are not on the allowlist (docs/architecture/solution-structure.md, #8602): "
            + string.Join(", ", unlisted) + ". Put the read behind a module contract, or add the file here with the reason in the PR.");
    }

    [Fact]
    public void TheAllowlist_HoldsNoFileThatNoLongerNamesAModuleDbContext()
    {
        var found = WebFilesNamingADbContext();

        var stale = Allowlist.Where(f => !found.Contains(f)).Order().ToList();
        Assert.True(stale.Count == 0,
            "These allowlist entries no longer name a module DbContext — remove them so the list keeps shrinking: " + string.Join(", ", stale));
    }

    private static HashSet<string> WebFilesNamingADbContext()
    {
        var webRoot = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");
        var found = Directory.EnumerateFiles(webRoot, "*.*", SearchOption.AllDirectories)
            .Where(p => p.EndsWith(".cs", StringComparison.Ordinal) || p.EndsWith(".razor", StringComparison.Ordinal))
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                     && !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(p => Path.GetRelativePath(webRoot, p).Replace('\\', '/'))
            .Where(rel => !CompositionRoot.Contains(rel))
            .Where(rel => ModuleDbContext.IsMatch(File.ReadAllText(Path.Combine(webRoot, rel))));
        return found.ToHashSet(StringComparer.Ordinal);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
