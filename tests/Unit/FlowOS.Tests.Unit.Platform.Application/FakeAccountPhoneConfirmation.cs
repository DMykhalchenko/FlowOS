using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;

namespace FlowOS.Tests.Unit.Platform.Application;

internal sealed class FakeAccountPhoneConfirmation : IAccountPhoneConfirmation
{
    private readonly HashSet<AccountPhoneKey> _existingAccounts = [];
    private readonly List<AccountPhoneKey> _confirmed = [];

    public IReadOnlyList<AccountPhoneKey> Confirmed => _confirmed;

    public void RegisterExistingAccount(AccountPhoneKey phone) => _existingAccounts.Add(phone);

    public Task<bool> ConfirmAsync(AccountPhoneKey phone, CancellationToken cancellationToken)
    {
        if (!_existingAccounts.Contains(phone))
            return Task.FromResult(false);

        _confirmed.Add(phone);
        return Task.FromResult(true);
    }
}
