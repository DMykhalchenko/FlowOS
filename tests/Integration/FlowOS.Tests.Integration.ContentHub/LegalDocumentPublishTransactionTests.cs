using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.ContentHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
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
[Collection(ContentHubPostgresCollection.Name)]
public sealed class LegalDocumentPublishTransactionTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"ch_legal_publish_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<ContentHubPlatformDbContext> Options() =>
        new DbContextOptionsBuilder<ContentHubPlatformDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    private static LegalDocument Draft(int version)
    {
        var now = DateTimeOffset.UtcNow;
        var document = LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Create(version), now);
        document.SetTranslation(LocaleCode.Create("uk"), $"Політика приватності v{version}", new LegalBody("Текст"), now, changeSummary: $"Зміни версії {version}.");
        document.SetTranslation(LocaleCode.Create("en"), $"Privacy Policy v{version}", new LegalBody("Text"), now, changeSummary: $"Changes of version {version}.");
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

            await new PublishLegalDocumentHandler(repo, TimeProvider.System)
                .HandleAsync(new PublishLegalDocumentCommand(v2.Id, new OperatorContext(PlatformActorId.New()), "a reason for the audit"), CancellationToken.None);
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
    //
    // It doubles as the test for what a LOST RACE looks like to a caller (#3567 review, B2). Checking for
    // a published version before writing settles the single-threaded case and cannot settle the
    // concurrent one: two publishes read the same current version, and the loser meets the index at
    // commit. That is unavoidable without locking a table for a rare administrative action — what is not
    // acceptable is a Postgres constraint name arriving in front of a person. This is the write the
    // handler's check cannot see, and it must surface as a domain refusal, not a DbUpdateException.
    [Fact]
    public async Task ASecondPublishedVersionOfOneKind_IsRefusedAsADomainError_NotARawDbUpdateException()
    {
        await MigrateAsync();
        await SeedPublishedV1Async();

        await using var ctx = new ContentHubPlatformDbContext(Options());
        var repo = new LegalDocumentRepository(ctx);

        var v2 = Draft(2);
        v2.Publish(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
        await repo.AddAsync(v2, CancellationToken.None);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => repo.SaveChangesAsync(CancellationToken.None));

        Assert.Equal("legal.concurrent_publish", error.Message);

        // The index is still the thing that refused it — asserted through the preserved inner exception,
        // so this stays a test of the DATABASE constraint and not merely of a string the repository
        // chooses. Drop the index and 23505 never happens, so this fails.
        var postgres = Assert.IsType<PostgresException>(
            Assert.IsType<DbUpdateException>(error.InnerException).InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, postgres.SqlState);
        Assert.Equal("uq_legal_documents_kind_published", postgres.ConstraintName);
    }

    // DEC-304 item 3 (#7558): the announced version waits behind the one in force, and at its date the sweep replaces it — against the
    // real unique indexes, which no fake models. The control is the second test: without the announced index two versions could wait.
    [Fact]
    public async Task AnAnnouncedVersion_BecomesTheOneInForce_AtItsDate_AndNotBefore()
    {
        await MigrateAsync();
        await SeedPublishedV1Async();
        var date = new DateTimeOffset(2099, 1, 1, 0, 0, 0, TimeSpan.Zero);

        await using (var ctx = new ContentHubPlatformDbContext(Options()))
        {
            var repo = new LegalDocumentRepository(ctx);
            var v2 = Draft(2);
            await repo.AddAsync(v2, CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
            await new PublishLegalDocumentHandler(repo, TimeProvider.System)
                .HandleAsync(new PublishLegalDocumentCommand(v2.Id, new OperatorContext(PlatformActorId.New()), "a reason for the audit", date), CancellationToken.None);
        }

        await using (var ctx = new ContentHubPlatformDbContext(Options()))
        {
            var rows = await ctx.LegalDocuments.Where(d => d.Kind == LegalDocumentKind.PrivacyPolicy).OrderBy(d => d.Version).ToListAsync();
            Assert.Equal([LegalDocumentStatus.Published, LegalDocumentStatus.Announced], rows.Select(r => r.Status));
        }

        await using (var ctx = new ContentHubPlatformDbContext(Options()))
        {
            var sweep = new ActivateAnnouncedLegalDocumentsHandler(
                new LegalDocumentRepository(ctx), Microsoft.Extensions.Logging.Abstractions.NullLogger<ActivateAnnouncedLegalDocumentsHandler>.Instance);
            Assert.Equal(0, await sweep.HandleAsync(new ActivateAnnouncedLegalDocumentsCommand(date.AddSeconds(-1)), CancellationToken.None));
            Assert.Equal(1, await sweep.HandleAsync(new ActivateAnnouncedLegalDocumentsCommand(date), CancellationToken.None));
        }

        await using (var ctx = new ContentHubPlatformDbContext(Options()))
        {
            var rows = await ctx.LegalDocuments.Where(d => d.Kind == LegalDocumentKind.PrivacyPolicy).OrderBy(d => d.Version).ToListAsync();
            Assert.Equal([LegalDocumentStatus.Superseded, LegalDocumentStatus.Published], rows.Select(r => r.Status));
        }
    }

    [Fact]
    public async Task ASecondAnnouncedVersionOfOneKind_IsRefusedByTheIndex_AsAnAnnouncementAlreadyPending()
    {
        await MigrateAsync();
        await SeedPublishedV1Async();
        var date = new DateTimeOffset(2099, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var now = new DateTimeOffset(2026, 8, 3, 12, 0, 0, TimeSpan.Zero);

        await using var ctx = new ContentHubPlatformDbContext(Options());
        var repo = new LegalDocumentRepository(ctx);
        var v2 = Draft(2);
        v2.Publish(date, now, previousVersionExists: true);
        await repo.AddAsync(v2, CancellationToken.None);
        await repo.SaveChangesAsync(CancellationToken.None);

        var v3 = Draft(3);
        v3.Publish(date.AddDays(30), now, previousVersionExists: true);
        await repo.AddAsync(v3, CancellationToken.None);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => repo.SaveChangesAsync(CancellationToken.None));

        Assert.Equal("legal.announcement_pending", error.Message);
        Assert.Equal("uq_legal_documents_kind_announced",
            Assert.IsType<PostgresException>(Assert.IsType<DbUpdateException>(error.InnerException).InnerException).ConstraintName);
    }
}
