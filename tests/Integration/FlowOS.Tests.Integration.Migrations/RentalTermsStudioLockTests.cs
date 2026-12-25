using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// ADR-0029 / net11 D12 — rental terms of one studio are changed one writer at a time: LockStudioAsync takes a transaction-scoped advisory
// lock keyed on the studio. The lock is the only thing that makes two parallel «set the terms» calls queue, so the test holds it from one
// context and asks for it from a second: the second must wait until the first commits, and a different studio must not wait at all.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class RentalTermsStudioLockTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly TimeSpan NotBlocked = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan StillWaiting = TimeSpan.FromMilliseconds(1500);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_rental_terms_lock_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private LeasingDbContext Context() =>
        new(new DbContextOptionsBuilder<LeasingDbContext>().UseNpgsql(_connectionString).Options);

    private static async Task<bool> CompletesWithinAsync(Task task, TimeSpan limit)
    {
        using var timer = new CancellationTokenSource();
        var first = await Task.WhenAny(task, Task.Delay(limit, timer.Token));
        await timer.CancelAsync();
        return first == task;
    }

    [Fact]
    public async Task ASecondWriterOfTheSameStudioWaitsUntilTheFirstCommits()
    {
        var studio = TenantId.New();

        await using var first = Context();
        var firstTerms = new RentalTermsRepository(first);
        await firstTerms.LockStudioAsync(studio, CancellationToken.None);

        await using var second = Context();
        var secondTerms = new RentalTermsRepository(second);
        var secondLock = secondTerms.LockStudioAsync(studio, CancellationToken.None);

        Assert.False(await CompletesWithinAsync(secondLock, StillWaiting), "the second writer took the studio while the first held it");

        await firstTerms.SaveChangesAsync(CancellationToken.None);

        Assert.True(await CompletesWithinAsync(secondLock, NotBlocked), "the second writer never got the studio after the first committed");
        await secondTerms.SaveChangesAsync(CancellationToken.None);
    }

    [Fact]
    public async Task AWriterOfAnotherStudioDoesNotWait()
    {
        await using var first = Context();
        var firstTerms = new RentalTermsRepository(first);
        await firstTerms.LockStudioAsync(TenantId.New(), CancellationToken.None);

        await using var second = Context();
        var secondTerms = new RentalTermsRepository(second);

        Assert.True(
            await CompletesWithinAsync(secondTerms.LockStudioAsync(TenantId.New(), CancellationToken.None), NotBlocked),
            "a writer of another studio waited behind this one");

        await firstTerms.SaveChangesAsync(CancellationToken.None);
        await secondTerms.SaveChangesAsync(CancellationToken.None);
    }
}
