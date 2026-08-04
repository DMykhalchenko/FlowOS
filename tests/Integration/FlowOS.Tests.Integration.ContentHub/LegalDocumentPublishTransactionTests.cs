using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.ContentHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace FlowOS.Tests.Integration.ContentHub;

/// <summary>
/// The one-published-version-per-kind invariant (INV-LEGAL-007) is enforced by a PARTIAL UNIQUE INDEX
/// (<c>uq_legal_documents_kind_published</c>), which no aggregate and no in-memory fake can see. So the
/// claim "publishing supersedes atomically and no raw 23505 reaches the caller" is only testable against
/// a real Postgres.
/// </summary>
/// <remarks>
/// This file deliberately contains its own CONTROL. An "it published and nothing threw" test passes
/// identically against a database where the index was never created — and a migration that silently
/// dropped it is exactly the regression worth catching. So the second test performs the two-step publish
/// the handler exists to avoid, and asserts it DOES raise 23505: only then does the first test's silence
/// mean the handler avoided something real.
/// </remarks>
[Trait("Category", "RequiresContainer")]
public sealed class LegalDocumentPublishTransactionTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("flowos_legal_publish_transaction_test")
        .WithUsername("test")
        .WithPassword("test")
        .Build();

    public Task InitializeAsync() => _postgres.StartAsync();
    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    private DbContextOptions<ContentHubPlatformDbContext> Options() =>
        new DbContextOptionsBuilder<ContentHubPlatformDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options;

    private static LegalDocument Draft(int version)
    {
        var now = DateTimeOffset.UtcNow;
        var document = LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Create(version), now);
        document.SetTranslation(LocaleCode.Create("uk"), $"Політика приватності v{version}", new LegalBody("Текст"), now);
        return document;
    }

    private async Task MigrateAsync()
    {
        await using var ctx = new ContentHubPlatformDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    private async Task<LegalDocumentId> SeedPublishedV1Async()
    {
        await using var ctx = new ContentHubPlatformDbContext(Options());
        var repo = new LegalDocumentRepository(ctx);
        var v1 = Draft(1);
        v1.Publish(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
        await repo.AddAsync(v1, CancellationToken.None);
        await repo.SaveChangesAsync(CancellationToken.None);
        return v1.Id;
    }

    [Fact]
    public async Task Publish_SupersedesTheCurrentVersion_WithoutTrippingThePartialUniqueIndex()
    {
        await MigrateAsync();
        await SeedPublishedV1Async();

        await using (var ctx = new ContentHubPlatformDbContext(Options()))
        {
            var repo = new LegalDocumentRepository(ctx);
            var v2 = Draft(2);
            await repo.AddAsync(v2, CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);

            await new PublishLegalDocumentHandler(repo)
                .HandleAsync(new PublishLegalDocumentCommand(v2.Id), CancellationToken.None);
        }

        await using (var ctx = new ContentHubPlatformDbContext(Options()))
        {
            // .Include, or the translations come back empty because they were never loaded — an
            // assertion about the QUERY that reads exactly like an assertion about the DATA.
            var rows = await ctx.LegalDocuments
                .Include(d => d.Translations)
                .Where(d => d.Kind == LegalDocumentKind.PrivacyPolicy)
                .OrderBy(d => d.Version)
                .ToListAsync();

            Assert.Equal(LegalDocumentStatus.Superseded, rows[0].Status);
            Assert.Equal(LegalDocumentStatus.Published, rows[1].Status);
            // The superseded text is still there. A consent record taken against v1 has to resolve to it
            // forever, so "supersede" must never have become "delete".
            Assert.NotEmpty(rows[0].Translations);
        }
    }

    // The control. Without it, the test above passes just as well against a database whose partial unique
    // index does not exist — which is the regression a migration edit would introduce.
    [Fact]
    public async Task TwoPublishedVersionsOfOneKind_AreRejectedByTheDatabase()
    {
        await MigrateAsync();
        await SeedPublishedV1Async();

        await using var ctx = new ContentHubPlatformDbContext(Options());
        var repo = new LegalDocumentRepository(ctx);

        var v2 = Draft(2);
        v2.Publish(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
        await repo.AddAsync(v2, CancellationToken.None);

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => repo.SaveChangesAsync(CancellationToken.None));

        var postgres = Assert.IsType<PostgresException>(error.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, postgres.SqlState);
        Assert.Equal("uq_legal_documents_kind_published", postgres.ConstraintName);
    }
}
