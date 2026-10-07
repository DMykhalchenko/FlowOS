// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Merges;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Merges;

namespace FlowOS.Tests.Unit.Platform.Application;

internal sealed class FakeAccountMergeStore : IAccountMergeStore
{
    private readonly Dictionary<Guid, FlowOSUser> _users;

    public List<AccountMerge> Merges { get; } = [];
    public HashSet<Guid> PrivilegedRoleHolders { get; } = [];
    public List<(Guid Survivor, Guid Retired)> MovedLogins { get; } = [];
    public List<Guid> DeletedLogins { get; } = [];
    public int SaveCount { get; private set; }

    public FakeAccountMergeStore(params FlowOSUser[] users) => _users = users.ToDictionary(u => u.Id);

    public Task<FlowOSUser?> FindAsync(Guid accountId, CancellationToken cancellationToken) =>
        Task.FromResult(_users.GetValueOrDefault(accountId));

    public Task<bool> HasMergeInProgressAsync(Guid accountIdA, Guid accountIdB, CancellationToken cancellationToken) =>
        Task.FromResult(Merges.Any(m =>
            m.Status == AccountMergeStatus.InProgress
            && ((m.SurvivorAccountId == accountIdA && m.RetiredAccountId == accountIdB)
                || (m.SurvivorAccountId == accountIdB && m.RetiredAccountId == accountIdA))));

    public Task<bool> HasMergeInProgressInvolvingAsync(Guid accountId, CancellationToken cancellationToken) =>
        Task.FromResult(Merges.Any(m =>
            m.Status == AccountMergeStatus.InProgress
            && (m.SurvivorAccountId == accountId || m.RetiredAccountId == accountId)));

    // EITHER side, not both — the retired account is always disabled regardless of which side holds the
    // role (found in review of #5975/PR #6105: this fake originally mirrored an AND bug in the real store; #6112).
    public Task<bool> HasPrivilegedRoleConflictAsync(
        Guid survivorAccountId, Guid retiredAccountId, CancellationToken cancellationToken) =>
        Task.FromResult(PrivilegedRoleHolders.Contains(survivorAccountId) || PrivilegedRoleHolders.Contains(retiredAccountId));

    public Task<bool> HasPrivilegedRoleAsync(Guid accountId, CancellationToken cancellationToken) =>
        Task.FromResult(PrivilegedRoleHolders.Contains(accountId));

    public Task MoveExternalLoginsAsync(Guid survivorAccountId, Guid retiredAccountId, CancellationToken cancellationToken)
    {
        MovedLogins.Add((survivorAccountId, retiredAccountId));
        return Task.CompletedTask;
    }

    public Task DeleteExternalLoginsAsync(Guid accountId, CancellationToken cancellationToken)
    {
        DeletedLogins.Add(accountId);
        return Task.CompletedTask;
    }

    public void Add(AccountMerge merge) => Merges.Add(merge);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        return Task.CompletedTask;
    }
}
