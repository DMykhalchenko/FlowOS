using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Tests.Unit.Platform.Application;

internal sealed class FakePhoneVerificationCodeRepository : IPhoneVerificationCodeRepository
{
    private readonly List<PhoneVerificationCode> _stored = [];

    public IReadOnlyList<PhoneVerificationCode> Stored => _stored;

    public Task AddAsync(PhoneVerificationCode code, CancellationToken cancellationToken)
    {
        _stored.Add(code);
        return Task.CompletedTask;
    }

    public Task<PhoneVerificationCode?> FindLatestAsync(
        AccountPhoneKey phone, PhoneOtpPurpose purpose, CancellationToken cancellationToken)
        => Task.FromResult(_stored
            .Where(c => c.Phone == phone && c.Purpose == purpose)
            .OrderByDescending(c => c.CreatedAtUtc)
            .FirstOrDefault());

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
