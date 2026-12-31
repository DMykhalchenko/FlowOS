// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Infrastructure.Persistence;

namespace FlowOS.Web.Legal;

/// <summary>The start-up seeding of the Legal area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class LegalWebExtensions
{
    // #3540 — called outside the applyMigrations block: an environment that applies its migrations by some other route would otherwise serve a consent line linking to a policy that was never
    // seeded. The seeder never throws: a failure degrades /privacy to its "not available yet" state rather than stopping the application.
    public static async Task SeedLegalDocumentsAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();

        // A test host without the table has nothing to seed (#13911).
        var database = scope.ServiceProvider.GetRequiredService<ContentHubPlatformDbContext>();
        if (!await app.Environment.LacksTableAsync(app.Configuration, database, "content_hub.legal_documents"))
            await LegalDocumentSeeder.SeedAsync(scope.ServiceProvider);
    }
}
