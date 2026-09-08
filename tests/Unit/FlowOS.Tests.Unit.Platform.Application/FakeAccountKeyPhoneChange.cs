using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;

namespace FlowOS.Tests.Unit.Platform.Application;

internal sealed class FakeAccountKeyPhoneChange : IAccountKeyPhoneChange
{
    private readonly Dictionary<Guid, AccountPhoneKey> _accounts = [];
    private readonly HashSet<AccountPhoneKey> _takenByOtherAccounts = [];
    private readonly List<(Guid ActorId, AccountPhoneKey Phone)> _changed = [];

    public IReadOnlyList<(Guid ActorId, AccountPhoneKey Phone)> Changed => _changed;

    public void RegisterExistingAccount(Guid actorId, AccountPhoneKey phone) => _accounts[actorId] = phone;

    public void RegisterPhoneTakenByAnotherAccount(AccountPhoneKey phone) => _takenByOtherAccounts.Add(phone);

    public Task<AccountKeyPhoneChangeResult> ChangeAsync(
        Guid actorId, AccountPhoneKey newPhone, CancellationToken cancellationToken)
    {
        if (!_accounts.ContainsKey(actorId))
            return Task.FromResult(AccountKeyPhoneChangeResult.AccountNotFound);

        if (_takenByOtherAccounts.Contains(newPhone))
            return Task.FromResult(AccountKeyPhoneChangeResult.PhoneAlreadyTaken);

        _accounts[actorId] = newPhone;
        _changed.Add((actorId, newPhone));
        return Task.FromResult(AccountKeyPhoneChangeResult.Succeeded);
    }
}
