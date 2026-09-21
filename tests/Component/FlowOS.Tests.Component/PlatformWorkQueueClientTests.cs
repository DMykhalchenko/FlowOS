using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Web.Platform;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// The privacy count behind the platform home (#5972). The queue read returns open rows first and a
/// resolved tail after, all under one cap — so whether the count is a lower bound depends on the open
/// rows alone, which is the part a diagram cannot say.
/// </summary>
public sealed class PlatformWorkQueueClientTests
{
    [Fact]
    public async Task ResolvedTailFillingTheCap_DoesNotMakeAnExactOpenCountALowerBound()
    {
        // 50 open + 150 resolved = 200 rows: the page is full, but every open request is in it.
        var client = ClientReturning([.. Open(50), .. Resolved(150)]);

        var count = await client.CountPrivacyRequestsAsync(CancellationToken.None);

        Assert.Equal(50, count.Open);
        Assert.False(count.IsLowerBound);
    }

    [Fact]
    public async Task OpenRowsFillingTheCap_ArePrintedAsALowerBound()
    {
        // 200 open rows: the cap cut the list, so 200 is "at least 200", never exactly 200.
        var client = ClientReturning(Open(GetPrivacyRequestQueueQueryHandler.Limit));

        var count = await client.CountPrivacyRequestsAsync(CancellationToken.None);

        Assert.Equal(GetPrivacyRequestQueueQueryHandler.Limit, count.Open);
        Assert.True(count.IsLowerBound);
    }

    [Fact]
    public async Task OverdueCount_UsesTheFulfilmentPromise_NotTheOpenCount()
    {
        var client = ClientReturning([Open(1, ageDays: 40)[0], Open(1, ageDays: 3)[0]]);

        var count = await client.CountPrivacyRequestsAsync(CancellationToken.None);

        Assert.Equal(2, count.Open);
        Assert.Equal(1, count.Overdue);
    }

    [Fact]
    public async Task AFailedRead_IsUnknown_NotZero()
    {
        var repository = Substitute.For<IPrivacyRequestRepository>();
        repository.GetQueueAsync(default, default, default).ReturnsForAnyArgs<Task<IReadOnlyList<PrivacyRequestQueueItem>>>(
            _ => throw new InvalidOperationException("boom"));

        var count = await ClientWith(repository).CountPrivacyRequestsAsync(CancellationToken.None);

        Assert.False(count.IsKnown);
        Assert.Null(count.Open);
    }

    private static PlatformWorkQueueClient ClientReturning(IReadOnlyList<PrivacyRequestQueueItem> rows)
    {
        var repository = Substitute.For<IPrivacyRequestRepository>();
        repository.GetQueueAsync(default, default, default).ReturnsForAnyArgs(rows);
        return ClientWith(repository);
    }

    private static PlatformWorkQueueClient ClientWith(IPrivacyRequestRepository repository)
    {
        var services = new ServiceCollection();
        services.AddSingleton(repository);
        services.AddScoped<GetPrivacyRequestQueueQueryHandler>();
        var provider = services.BuildServiceProvider();
        return new PlatformWorkQueueClient(
            provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<PlatformWorkQueueClient>.Instance);
    }

    private static List<PrivacyRequestQueueItem> Open(int count, int ageDays = 3) =>
        [.. Enumerable.Range(0, count).Select(_ => Row("Requested", ageDays))];

    private static List<PrivacyRequestQueueItem> Resolved(int count) =>
        [.. Enumerable.Range(0, count).Select(_ => Row("Completed", 10))];

    private static PrivacyRequestQueueItem Row(string status, int ageDays) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "x@example.com", "DataExport", status,
            DateTimeOffset.UtcNow.AddDays(-ageDays), null, null, null, null);
}
