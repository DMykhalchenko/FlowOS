// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.Messenger.Application;

// In-memory, and like the real one it knows nothing about tenants. It does NOT emulate the partial unique
// indexes — those are the integration tests' job — but SaveCount lets a test assert that superseding is
// two saves, which is what the indexes need.
internal sealed class FakePlatformBindingRepository : IPlatformMessengerBindingRepository
{
    public List<PlatformMessengerBinding> Rows { get; } = [];
    public int SaveCount { get; private set; }
    public int DiscardCount { get; private set; }

    /// <summary>Makes the next save throw, as a lost unique-index race would.</summary>
    public bool FailNextSave { get; set; }

    public Task<PlatformMessengerBinding?> FindByCodeAsync(string code, CancellationToken cancellationToken) =>
        Task.FromResult(Rows.FirstOrDefault(b => b.Code == code));

    public Task<PlatformMessengerBinding?> FindActiveByActorAsync(
        PlatformActorId actorId, MessengerSurface surface, CancellationToken cancellationToken) =>
        Task.FromResult(Rows.FirstOrDefault(b => b.ActorId == actorId && b.Surface == surface && b.IsActive));

    public Task<PlatformMessengerBinding?> FindUsableByPsidAsync(
        MetaPageId pageId, MessengerSurface surface, string pageScopedUserId, CancellationToken cancellationToken) =>
        Task.FromResult(Rows.FirstOrDefault(b =>
            b.PageId == pageId && b.Surface == surface && b.PageScopedUserId == pageScopedUserId
            && b.Status is PlatformMessengerBindingStatus.Active or PlatformMessengerBindingStatus.Failed));

    public Task<IReadOnlyList<PlatformMessengerBinding>> FindLiveForActorAsync(
        PlatformActorId actorId, DateTimeOffset now, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PlatformMessengerBinding>>(Rows
            .Where(b => b.ActorId == actorId && b.Status != PlatformMessengerBindingStatus.Revoked
                && (b.Status != PlatformMessengerBindingStatus.Pending || b.ExpiresAtUtc >= now))
            .ToList());

    public Task<IReadOnlyList<PlatformMessengerBinding>> FindAllForActorAsync(
        PlatformActorId actorId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PlatformMessengerBinding>>(Rows.Where(b => b.ActorId == actorId).ToList());

    public Task AddAsync(PlatformMessengerBinding binding, CancellationToken cancellationToken)
    {
        Rows.Add(binding);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        if (FailNextSave)
        {
            FailNextSave = false;
            throw new InvalidOperationException("simulated concurrent update");
        }

        SaveCount++;
        return Task.CompletedTask;
    }

    public void DiscardUnsavedChanges() => DiscardCount++;
}
