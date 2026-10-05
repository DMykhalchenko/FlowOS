// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Domain.Feedback;
using FlowOS.Modules.Platform.Infrastructure.Feedback;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

/// <summary>
/// #6977 released leg — proves <c>GetOptedInByLinkedIssueNumbersAsync</c> translates and selects against a real
/// database: the predicate combines a nullable int column (<c>LinkedIssueNumber IN (…)</c>) with a
/// value-converted nullable Guid (<c>submitted_by IS NOT NULL</c>), the shape most at risk of not translating.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class FeedbackSubmissionReleasedQueryTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);
    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        var databaseName = $"platform_feedback_released_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new PlatformDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private DbContextOptions<PlatformDbContext> Options() =>
        new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
            .AddInterceptors(_interceptor)
            .Options;

    private PlatformDbContext Db() => new(Options());

    private static FeedbackSubmission Linked(int? issueNumber, bool optedIn)
    {
        var submission = FeedbackSubmission.Capture(
            "Margaret", "you@example.com", "Something looks broken", null, DateTimeOffset.UtcNow,
            optedIn ? PlatformActorId.New() : null);
        if (issueNumber is not null)
            submission.LinkIssue(issueNumber);
        return submission;
    }

    [Fact]
    public async Task ReturnsOnlyOptedInSubmissionsWhoseLinkedIssueIsInTheReleasedSet()
    {
        var wanted = Linked(7001, optedIn: true);          // opted-in + released issue → returned
        var otherIssue = Linked(7002, optedIn: true);      // opted-in but a different issue → excluded
        var notOptedIn = Linked(7001, optedIn: false);     // released issue but no reach-back actor → excluded
        var noIssue = Linked(null, optedIn: true);         // opted-in but never linked to an issue → excluded

        await using (var db = Db())
        {
            db.FeedbackSubmissions.AddRange(wanted, otherIssue, notOptedIn, noIssue);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var ids = await new FeedbackSubmissionRepository(read)
            .GetOptedInByLinkedIssueNumbersAsync([7001], default);

        Assert.Equal([wanted.Id], ids);
    }

    [Fact]
    public async Task EmptyReleasedSet_ReturnsNothing_WithoutQuerying()
    {
        await using (var db = Db())
        {
            db.FeedbackSubmissions.Add(Linked(7001, optedIn: true));
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var ids = await new FeedbackSubmissionRepository(read)
            .GetOptedInByLinkedIssueNumbersAsync([], default);

        Assert.Empty(ids);
    }
}
