using FlowOS.Modules.Platform.Application.Releases;
using FlowOS.Modules.Platform.Domain.Releases;
using FlowOS.Web.WhatsNew;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class ReleasePublicationWorkerTests
{
    private static ChangelogRelease Release(string window, params ChangelogEntry[] entries) =>
        new(window, new DateOnly(2026, 10, 5), new DateOnly(2026, 10, 11), entries);

    private static ChangelogEntry Entry(ChangelogAudience a, int issue) => new(a, "text", issue);

    private static (ReleasePublicationWorker Worker, FakeRepository Repo) Build(
        ChangelogLoadResult changelog, bool throwOnSave = false, params string[] alreadyPublished)
    {
        var repo = new FakeRepository(throwOnSave, alreadyPublished);
        var services = new ServiceCollection();
        services.AddSingleton<IReleasePublicationRepository>(repo);
        services.AddScoped<PublishReleaseWindowsHandler>();
        var provider = services.BuildServiceProvider();
        var worker = new ReleasePublicationWorker(
            provider.GetRequiredService<IServiceScopeFactory>(),
            new FixedChangelogSource(changelog),
            NullLogger<ReleasePublicationWorker>.Instance);
        return (worker, repo);
    }

    [Fact]
    public void TheMapper_TurnsAChangelogWindowIntoDistinctAudienceNamesAndIssueNumbers()
    {
        var window = ReleaseWindowMapper.ToReleaseWindow(Release(
            "2026-W41",
            Entry(ChangelogAudience.Studio, 6988),
            Entry(ChangelogAudience.Client, 6986),
            Entry(ChangelogAudience.Studio, 6988)));

        Assert.Equal("2026-W41", window.WindowId);
        Assert.Equal(["studio", "client"], window.Audiences);
        Assert.Equal([6988, 6986], window.IssueNumbers);
    }

    [Fact]
    public async Task APublishingRun_AnnouncesANewWindow_AndReportsSuccess()
    {
        var (worker, repo) = Build(
            new ChangelogLoadResult([Release("2026-W41", Entry(ChangelogAudience.Client, 1))], []),
            alreadyPublished: "2026-W40");

        var ok = await worker.TryPublishAsync(1, CancellationToken.None);

        Assert.True(ok);
        var published = Assert.Single(repo.Added);
        Assert.Equal("2026-W41", published.WindowId);
        Assert.IsType<ReleaseNotePublished>(Assert.Single(published.DomainEvents));
    }

    [Fact]
    public async Task AWindowThatFailedToParse_IsNotPublished_AndTheRestStillAre()
    {
        var (worker, repo) = Build(
            new ChangelogLoadResult([Release("2026-W41", Entry(ChangelogAudience.Client, 1))], ["2026-W40"]),
            alreadyPublished: "2026-W39");

        var ok = await worker.TryPublishAsync(1, CancellationToken.None);

        Assert.True(ok);
        Assert.Equal(["2026-W41"], repo.Added.Select(p => p.WindowId));
    }

    [Fact]
    public async Task ADatabaseFailure_IsReportedAsNotPublished_SoTheWorkerRetries_NotThrown()
    {
        var (worker, _) = Build(
            new ChangelogLoadResult([Release("2026-W41", Entry(ChangelogAudience.Client, 1))], []),
            throwOnSave: true,
            alreadyPublished: "2026-W40");

        var ok = await worker.TryPublishAsync(1, CancellationToken.None);

        Assert.False(ok);
    }

    private sealed class FixedChangelogSource(ChangelogLoadResult result) : IChangelogSource
    {
        public ChangelogLoadResult Load() => result;
    }

    private sealed class FakeRepository(bool throwOnSave, string[] alreadyPublished) : IReleasePublicationRepository
    {
        public List<ReleasePublication> Added { get; } = [];

        public Task AddAsync(ReleasePublication publication, CancellationToken cancellationToken)
        {
            Added.Add(publication);
            return Task.CompletedTask;
        }

        public Task<IReadOnlySet<string>> GetPublishedWindowIdsAsync(CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlySet<string>>(alreadyPublished.ToHashSet());

        public Task SaveChangesAsync(CancellationToken cancellationToken)
            => throwOnSave ? throw new InvalidOperationException("db down") : Task.CompletedTask;
    }
}
