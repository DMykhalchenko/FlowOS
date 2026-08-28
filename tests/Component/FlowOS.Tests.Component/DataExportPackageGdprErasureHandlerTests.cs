// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Web.Privacy;
using Xunit;

namespace FlowOS.Tests.Component;

// #4666 — the GDPR-erasure-triggered half of archive collection: PrivacyRequestCompleted
// (RequestType==AccountDeletion) must collect every DataExportPackage archive the erased actor holds,
// whether or not its delivery link has expired yet.
public sealed class DataExportPackageGdprErasureHandlerTests
{
    private const string Token = "export-token-for-tests-only";
    private static readonly PlatformActorId ActorId = new(Guid.NewGuid());

    private static OutboxMessage CompletedMessage(PlatformActorId actorId, PrivacyRequestType requestType) =>
        OutboxMessage.For(
            null,
            typeof(PrivacyRequestCompleted).FullName!,
            JsonSerializer.Serialize(new PrivacyRequestCompleted(
                actorId, new PrivacyRequestId(Guid.NewGuid()), requestType, "operator@flowos.app", DateTimeOffset.UtcNow)),
            DateTimeOffset.UtcNow);

    private static DataExportPackage BuiltPackage(PlatformActorId actorId, DateTimeOffset now, string artifactRef)
    {
        var package = DataExportPackage.Begin(actorId, new PrivacyRequestId(Guid.NewGuid()), now);
        package.Build(artifactRef, DataExportDeliveryLink.Issue(Token, now), now);
        package.ClearDomainEvents();
        return package;
    }

    [Fact]
    public async Task AccountDeletionCompleted_CollectsThePackage_EvenWithALiveLink()
    {
        var now = DateTimeOffset.UtcNow;
        var repository = new StubDataExportPackageRepository();
        var store = new StubPrivacyExportStore();
        var package = BuiltPackage(ActorId, now, "privacy-exports/e/package.zip");
        await repository.AddAsync(package, CancellationToken.None);

        var handler = new DataExportPackageGdprErasureHandler(
            new CollectDataExportArchivesForErasureHandler(repository, store));

        await handler.HandleAsync(CompletedMessage(ActorId, PrivacyRequestType.AccountDeletion), CancellationToken.None);

        Assert.Null(package.ArtifactRef);
        Assert.Contains("privacy-exports/e/package.zip", store.Deleted);
    }

    // The event fires for both obligations (#3860's terminal pair); a data-export completion must never
    // collect anything — the export was just handed over, not the actor deleted.
    [Fact]
    public async Task DataExportCompleted_DoesNotCollectAnything()
    {
        var now = DateTimeOffset.UtcNow;
        var repository = new StubDataExportPackageRepository();
        var store = new StubPrivacyExportStore();
        var package = BuiltPackage(ActorId, now, "privacy-exports/f/package.zip");
        await repository.AddAsync(package, CancellationToken.None);

        var handler = new DataExportPackageGdprErasureHandler(
            new CollectDataExportArchivesForErasureHandler(repository, store));

        await handler.HandleAsync(CompletedMessage(ActorId, PrivacyRequestType.DataExport), CancellationToken.None);

        Assert.Equal("privacy-exports/f/package.zip", package.ArtifactRef);
        Assert.Empty(store.Deleted);
    }

    [Fact]
    public async Task AccountDeletionCompleted_ForActorWithNoPackage_DoesNothing_AndDoesNotThrow()
    {
        var repository = new StubDataExportPackageRepository();
        var store = new StubPrivacyExportStore();

        var handler = new DataExportPackageGdprErasureHandler(
            new CollectDataExportArchivesForErasureHandler(repository, store));

        await handler.HandleAsync(CompletedMessage(ActorId, PrivacyRequestType.AccountDeletion), CancellationToken.None);
    }

    private sealed class StubDataExportPackageRepository : IDataExportPackageRepository
    {
        private readonly List<DataExportPackage> _store = [];

        public Task<DataExportPackage?> FindByIdAsync(DataExportPackageId id, CancellationToken cancellationToken)
            => Task.FromResult(_store.FirstOrDefault(p => p.Id == id));

        public Task<DataExportPackage?> FindByRequestAsync(PrivacyRequestId requestId, CancellationToken cancellationToken)
            => Task.FromResult(_store.FirstOrDefault(p => p.PrivacyRequestId == requestId));

        public Task AddAsync(DataExportPackage package, CancellationToken cancellationToken)
        {
            _store.Add(package);
            return Task.CompletedTask;
        }

        public Task<DataExportPackage?> ReReadAsync(DataExportPackage package, CancellationToken cancellationToken)
            => Task.FromResult<DataExportPackage?>(package);

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken) => Task.FromResult(true);

        public Task<IReadOnlyList<DataExportPackage>> GetExpiredWithArtifactAsync(
            DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
            => Task.FromResult((IReadOnlyList<DataExportPackage>)_store
                .Where(p => p.ArtifactRef is not null && p.DeliveryLink is { } link && link.IsExpired(now))
                .ToList());

        public Task<IReadOnlyList<DataExportPackage>> GetWithArtifactByActorAsync(
            PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult((IReadOnlyList<DataExportPackage>)_store
                .Where(p => p.ActorId == actorId && p.ArtifactRef is not null)
                .ToList());

        public Task<IReadOnlyList<DataExportPackage>> GetStalledBuiltAsync(
            DateTimeOffset builtBefore, int batchSize, CancellationToken cancellationToken)
            => Task.FromResult((IReadOnlyList<DataExportPackage>)_store
                .Where(p => p.Status == DataExportPackageStatus.Built && p.BuiltAtUtc < builtBefore)
                .ToList());
    }

    private sealed class StubPrivacyExportStore : IPrivacyExportStore
    {
        public List<string> Deleted { get; } = [];

        public Task PutAsync(string reference, byte[] content, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<byte[]?> GetAsync(string reference, CancellationToken cancellationToken = default)
            => Task.FromResult<byte[]?>(null);

        public Task DeleteAsync(string reference, CancellationToken cancellationToken = default)
        {
            Deleted.Add(reference);
            return Task.CompletedTask;
        }
    }
}
