using System.Diagnostics.Metrics;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Platform.Application.SearchEngines;
using FlowOS.Modules.Platform.Domain.SearchEngines;
using FlowOS.Web.SEO;
using FlowOS.Web.SEO.IndexNow;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Component;

// #13859 — what the hourly sweep announces, and what it must not announce twice.
public sealed class IndexNowSitemapAnnouncerTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 30, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeStore _store = new();
    private readonly FakeSubmitter _submitter = new();
    private readonly SettableClock _clock = new(Start);

    [Fact]
    public async Task TheFirstSweep_AnnouncesEveryAddress_AndTheEnglishOneOfAPageThatHasIt()
    {
        var announced = await SweepAsync(new("/pricing", null), new("/s/syntez", null));

        Assert.Equal(2, announced);
        Assert.Equal(["/pricing", "/en/pricing", "/s/syntez"], Assert.Single(_submitter.Batches));
        Assert.Equal(["/pricing", "/s/syntez"], _store.Rows.Select(r => r.Path));
    }

    [Fact]
    public async Task ASecondSweepOverTheSameSitemap_SendsNothing()
    {
        await SweepAsync(new("/pricing", null), new("/guides", Start));
        _submitter.Batches.Clear();
        _clock.Now = Start.AddDays(10);

        Assert.Equal(0, await SweepAsync(new("/pricing", null), new("/guides", Start)));
        Assert.Empty(_submitter.Batches);
    }

    [Fact]
    public async Task OnlyTheChangedAndTheNewAddress_AreAnnounced()
    {
        await SweepAsync(new("/guides", Start), new("/s/syntez", null));
        _submitter.Batches.Clear();
        _clock.Now = Start.AddDays(2);

        await SweepAsync(new("/guides", Start.AddDays(1)), new("/s/syntez", null), new("/guides/new", Start.AddDays(1)));

        Assert.Equal(["/guides", "/guides/new"], Assert.Single(_submitter.Batches));
    }

    [Fact]
    public async Task ARefusedBatch_IsNotRecorded_AndGoesOutOnTheNextSweep()
    {
        _submitter.Accepts = false;
        Assert.Equal(0, await SweepAsync(new SitemapEntry("/partners", null)));
        Assert.Empty(_store.Rows);

        _submitter.Accepts = true;
        Assert.Equal(1, await SweepAsync(new SitemapEntry("/partners", null)));
        Assert.Equal(2, _submitter.Batches.Count);
    }

    [Fact]
    public async Task AnAddressThatLeftTheSitemap_IsForgotten_AndAnnouncedAgainWhenItComesBack()
    {
        await SweepAsync(new("/p/anna", null), new("/partners", null));
        await SweepAsync(new SitemapEntry("/partners", null));
        Assert.Equal(["/partners"], _store.Rows.Select(r => r.Path));
        _submitter.Batches.Clear();

        await SweepAsync(new("/p/anna", null), new("/partners", null));

        Assert.Equal(["/p/anna"], Assert.Single(_submitter.Batches));
    }

    [Fact]
    public async Task ALongSitemap_GoesOutInBatches()
    {
        var entries = Enumerable.Range(0, IndexNowSitemapAnnouncer.BatchSize + 1).Select(i => new SitemapEntry($"/p/teacher-{i}", null)).ToArray();

        await SweepAsync(entries);

        Assert.Equal([IndexNowSitemapAnnouncer.BatchSize, 1], _submitter.Batches.Select(b => b.Count));
    }

    // An empty scope factory resolves nothing: with a key the sweep fails on its first read, without one it never gets there.
    [Fact]
    public async Task WithoutAKey_TheWorkerReadsNothing()
    {
        await Worker(key: string.Empty).SweepAsync(CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Worker(new string('a', 16)).SweepAsync(CancellationToken.None));
    }

    private static IndexNowSitemapWorker Worker(string key)
    {
        var registration = new WorkerHeartbeatRegistration(
            typeof(IndexNowSitemapWorker), "indexnow-sitemap", IndexNowSitemapWorker.SweepInterval,
            WorkerHeartbeatServiceCollectionExtensions.StalenessThresholdFor(
                IndexNowSitemapWorker.SweepInterval, WorkerHeartbeatServiceCollectionExtensions.DefaultStalenessFactor));
        var registry = new WorkerHeartbeatRegistry(
            TimeProvider.System, new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<IMeterFactory>());

        return new IndexNowSitemapWorker(
            new WorkerHeartbeatContext(registry, [registration]),
            new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new IndexNowOptions { Key = key }),
            NullLogger<IndexNowSitemapWorker>.Instance);
    }

    private Task<int> SweepAsync(params SitemapEntry[] entries) =>
        new IndexNowSitemapAnnouncer(_store, _submitter, _clock).AnnounceAsync(entries, CancellationToken.None);

    private sealed class SettableClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeStore : ISearchAnnouncementStore
    {
        public List<SearchAnnouncement> Rows { get; } = [];

        public Task<IReadOnlyList<SearchAnnouncement>> GetAllAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SearchAnnouncement>>([.. Rows]);

        public void Add(SearchAnnouncement announcement) => Rows.Add(announcement);

        public void Remove(SearchAnnouncement announcement) => Rows.Remove(announcement);

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeSubmitter : IIndexNowSubmitter
    {
        public bool Accepts { get; set; } = true;

        public List<IReadOnlyList<string>> Batches { get; } = [];

        public Task SubmitAsync(string path, CancellationToken ct) => SubmitManyAsync([path], ct);

        public Task<bool> SubmitManyAsync(IReadOnlyList<string> paths, CancellationToken ct)
        {
            Batches.Add(paths);
            return Task.FromResult(Accepts);
        }
    }
}
