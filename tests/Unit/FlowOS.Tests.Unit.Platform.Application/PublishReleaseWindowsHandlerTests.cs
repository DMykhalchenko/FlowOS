using FlowOS.Modules.Platform.Application.Releases;
using FlowOS.Modules.Platform.Domain.Releases;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

public sealed class PublishReleaseWindowsHandlerTests
{
    private static ReleaseWindow Window(string id, params int[] issues) =>
        new(id, [ReleaseAudiences.Client], issues);

    [Fact]
    public async Task TheFirstRun_OnAnEmptyDatabase_BaselinesEveryWindowSilently()
    {
        var repository = new FakeReleasePublicationRepository();
        var handler = new PublishReleaseWindowsHandler(repository);

        var announced = await handler.HandleAsync(
            new PublishReleaseWindowsCommand([Window("2026-W40", 1), Window("2026-W41", 2)]), CancellationToken.None);

        Assert.Empty(announced);
        Assert.Equal(["2026-W40", "2026-W41"], repository.Added.Select(p => p.WindowId));
        Assert.All(repository.Added, p => Assert.Empty(p.DomainEvents));
        Assert.All(repository.Added, p => Assert.False(p.Announced));
        Assert.Equal(1, repository.SaveCount);
    }

    [Fact]
    public async Task ALaterRun_AnnouncesOnlyTheNewWindows_OldestFirst()
    {
        var repository = new FakeReleasePublicationRepository("2026-W40");
        var handler = new PublishReleaseWindowsHandler(repository);

        var announced = await handler.HandleAsync(
            new PublishReleaseWindowsCommand([Window("2026-W42", 3), Window("2026-W40", 1), Window("2026-W41", 2)]),
            CancellationToken.None);

        Assert.Equal(["2026-W41", "2026-W42"], announced);
        Assert.Equal(["2026-W41", "2026-W42"], repository.Added.Select(p => p.WindowId));
        var events = repository.Added.Select(p => Assert.IsType<ReleaseNotePublished>(Assert.Single(p.DomainEvents))).ToList();
        Assert.Equal([2], events[0].IssueNumbers);
        Assert.Equal([3], events[1].IssueNumbers);
    }

    [Fact]
    public async Task RunningTwiceWithTheSameWindows_DoesNothingTheSecondTime()
    {
        var repository = new FakeReleasePublicationRepository("2026-W40");
        var handler = new PublishReleaseWindowsHandler(repository);
        var command = new PublishReleaseWindowsCommand([Window("2026-W40", 1), Window("2026-W41", 2)]);

        await handler.HandleAsync(command, CancellationToken.None);
        repository.MarkAddedAsPublished();
        var second = await handler.HandleAsync(command, CancellationToken.None);

        Assert.Empty(second);
        Assert.Single(repository.Added);
        Assert.Equal(1, repository.SaveCount);
    }

    [Fact]
    public async Task ADuplicateWindowInOneCall_IsPublishedOnce()
    {
        var repository = new FakeReleasePublicationRepository("2026-W40");
        var handler = new PublishReleaseWindowsHandler(repository);

        var announced = await handler.HandleAsync(
            new PublishReleaseWindowsCommand([Window("2026-W41", 2), Window("2026-W41", 2)]), CancellationToken.None);

        Assert.Equal(["2026-W41"], announced);
        Assert.Single(repository.Added);
    }

    [Fact]
    public async Task NothingNew_DoesNotSave()
    {
        var repository = new FakeReleasePublicationRepository("2026-W40");
        var handler = new PublishReleaseWindowsHandler(repository);

        await handler.HandleAsync(new PublishReleaseWindowsCommand([Window("2026-W40", 1)]), CancellationToken.None);

        Assert.Equal(0, repository.SaveCount);
    }

    private sealed class FakeReleasePublicationRepository(params string[] alreadyPublished) : IReleasePublicationRepository
    {
        private readonly HashSet<string> _published = [.. alreadyPublished];

        public List<ReleasePublication> Added { get; } = [];
        public int SaveCount { get; private set; }

        public Task AddAsync(ReleasePublication publication, CancellationToken cancellationToken)
        {
            Added.Add(publication);
            return Task.CompletedTask;
        }

        public Task<IReadOnlySet<string>> GetPublishedWindowIdsAsync(CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlySet<string>>(_published.ToHashSet());

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            SaveCount++;
            return Task.CompletedTask;
        }

        public void MarkAddedAsPublished()
        {
            foreach (var p in Added)
                _published.Add(p.WindowId);
        }
    }
}
