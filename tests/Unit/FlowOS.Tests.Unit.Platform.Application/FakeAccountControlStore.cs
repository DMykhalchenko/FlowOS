// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Tests.Unit.Platform.Application;

internal sealed class FakeAccountControlStore : IAccountControlStore
{
    private readonly Dictionary<Guid, FlowOSUser> _users = [];

    public HashSet<Guid> LastUsablePlatformOwners { get; } = [];
    public int SaveCount { get; private set; }

    public FakeAccountControlStore(params FlowOSUser[] users)
    {
        foreach (var user in users)
            _users[user.Id] = user;
    }

    public Task<FlowOSUser?> FindAsync(Guid accountId, CancellationToken cancellationToken) =>
        Task.FromResult(_users.GetValueOrDefault(accountId));

    public Task<bool> IsLastUsablePlatformOwnerAsync(Guid accountId, CancellationToken cancellationToken) =>
        Task.FromResult(LastUsablePlatformOwners.Contains(accountId));

    public Task<IReadOnlyList<Guid>> OperatorLockedAccountIdsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>([.. _users.Values.Where(u => u.IsOperatorLocked).Select(u => u.Id)]);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        return Task.CompletedTask;
    }
}
