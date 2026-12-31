// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #13886: the steps of a privacy request and the changes of an audit entry are complex collections over the same jsonb
// columns. What was stored before must still read, a NULL column must read as an empty list, and a changed list must save.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class ComplexJsonCollectionsTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 10, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_complex_json_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var context = Context();
        await context.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private PlatformDbContext Context() =>
        new(new DbContextOptionsBuilder<PlatformDbContext>().UseNpgsql(_connectionString).Options);

    [Fact]
    public async Task Steps_SaveAChangedList_AndReadADocumentStoredBefore()
    {
        var request = PrivacyRequest.Request(PlatformActorId.From(Guid.NewGuid()), PrivacyRequestType.AccountDeletion, Now);
        request.ConfirmIdentity("operator", Now);
        request.RecordFound("operator", Now);
        request.RecordSpacesNotified("operator", 2, 5, Now);

        await using (var context = Context())
        {
            context.PrivacyRequests.Add(request);
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using (var context = Context())
        {
            var stored = await context.PrivacyRequests.SingleAsync(r => r.Id == request.Id, TestContext.Current.CancellationToken);
            Assert.Equal(request.Steps, stored.Steps);
            stored.RecordSpacesNotified("operator", 5, 5, Now.AddHours(1));
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using (var context = Context())
        {
            var stored = await context.PrivacyRequests.SingleAsync(r => r.Id == request.Id, TestContext.Current.CancellationToken);
            Assert.Equal(3, stored.Steps.Count);
            Assert.Equal(5, stored.Steps.Single(s => s.Kind == PrivacyRequestStepKind.SpacesNotified).Done);

            // The document the owned-type mapping wrote: the same keys, the kind by name.
            var document = """[{"Kind": "Confirmed", "Actor": "before", "AtUtc": "2026-10-01T09:00:00+00:00", "Done": 1, "Total": 1}]""";
            await context.Database.ExecuteSqlRawAsync(
                """UPDATE platform.privacy_requests SET steps = {0}::jsonb WHERE id = {1}""",
                [document, request.Id.Value], TestContext.Current.CancellationToken);
        }

        await using (var context = Context())
        {
            var stored = await context.PrivacyRequests.SingleAsync(r => r.Id == request.Id, TestContext.Current.CancellationToken);
            var step = Assert.Single(stored.Steps);
            Assert.Equal((PrivacyRequestStepKind.Confirmed, "before"), (step.Kind, step.Actor));
        }
    }

    [Fact]
    public async Task ANullColumn_ReadsAsAnEmptyList()
    {
        var request = PrivacyRequest.Request(PlatformActorId.From(Guid.NewGuid()), PrivacyRequestType.AccountDeletion, Now);
        var entry = OperatorAuditEntry.RecordChange(
            PlatformActorId.From(Guid.NewGuid()), "user.lock", OperatorAuditSubjectKind.User, Guid.NewGuid(), null, "reason", null, Now,
            changes: [new OperatorAuditFieldChange(OperatorAuditFields.UserLocked, OperatorAuditFields.False, OperatorAuditFields.True)]);

        await using (var context = Context())
        {
            context.PrivacyRequests.Add(request);
            context.Set<OperatorAuditEntry>().Add(entry);
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using (var context = Context())
        {
            var stored = await context.Set<OperatorAuditEntry>().SingleAsync(e => e.Id == entry.Id, TestContext.Current.CancellationToken);
            Assert.Equal(entry.Changes, stored.Changes);

            await context.Database.ExecuteSqlRawAsync("UPDATE platform.operator_audit_entries SET changes = NULL", TestContext.Current.CancellationToken);
            await context.Database.ExecuteSqlRawAsync("UPDATE platform.privacy_requests SET steps = NULL", TestContext.Current.CancellationToken);
        }

        await using (var context = Context())
        {
            var stored = await context.Set<OperatorAuditEntry>().SingleAsync(e => e.Id == entry.Id, TestContext.Current.CancellationToken);
            var unchanged = await context.PrivacyRequests.SingleAsync(r => r.Id == request.Id, TestContext.Current.CancellationToken);
            Assert.Empty(stored.Changes);
            Assert.Empty(unchanged.Steps);
        }
    }
}
