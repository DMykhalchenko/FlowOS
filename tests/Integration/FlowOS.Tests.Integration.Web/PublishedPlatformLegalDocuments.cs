// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.ContentHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Integration.Web;

// DEC-281 — makes sure a published edition of the platform terms and of the privacy policy exists (the migrations may already have put version 1 there) and returns the versions in force,
// so the door under test is held to what the database says and not to a number the test invented.
internal static class PublishedPlatformLegalDocuments
{
    public static async Task<(int Terms, int Policy)> EnsureAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ContentHubPlatformDbContext>();
        var now = new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.Zero);

        foreach (var kind in new[] { LegalDocumentKind.TermsOfService, LegalDocumentKind.PrivacyPolicy })
        {
            if (await db.LegalDocuments.AnyAsync(d => d.Kind == kind && d.Status == LegalDocumentStatus.Published))
                continue;

            var document = LegalDocument.Draft(kind, DocumentVersion.Initial, now);
            document.SetTranslation(LocaleCode.Create("uk"), kind.ToString(), new LegalBody("Текст"), now);
            document.SetTranslation(LocaleCode.Create("en"), kind.ToString(), new LegalBody("Text"), now);
            document.Publish(now, now);
            db.LegalDocuments.Add(document);
        }

        await db.SaveChangesAsync();

        var terms = await db.LegalDocuments.AsNoTracking().SingleAsync(d => d.Kind == LegalDocumentKind.TermsOfService && d.Status == LegalDocumentStatus.Published);
        var policy = await db.LegalDocuments.AsNoTracking().SingleAsync(d => d.Kind == LegalDocumentKind.PrivacyPolicy && d.Status == LegalDocumentStatus.Published);
        return (terms.Version.Value, policy.Version.Value);
    }
}
