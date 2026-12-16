// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.PlatformAdmin;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>#5988 — the SMS-issuance count behind <c>/platform/notifications</c>'s SMS section.</summary>
public sealed class PlatformAdminSmsRepositoryTests
{
    private static PlatformDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<PlatformDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    [Fact]
    public async Task CountsRowsIssuedWithinTheWindow_AcrossEveryPurpose()
    {
        using var db = CreateDb();
        var now = DateTimeOffset.UtcNow;
        var phone = AccountPhoneKey.Create("+380671234598");

        db.PhoneVerificationCodes.Add(PhoneVerificationCode.Issue(phone, PhoneOtpPurpose.PhoneOwnership, "111111", now.AddDays(-1)));
        db.PhoneVerificationCodes.Add(PhoneVerificationCode.Issue(phone, PhoneOtpPurpose.AccountKeyPhoneChange, "222222", now.AddDays(-2)));
        db.PhoneVerificationCodes.Add(PhoneVerificationCode.Issue(phone, PhoneOtpPurpose.PhoneOwnership, "333333", now.AddDays(-45)));
        await db.SaveChangesAsync();

        var count = await new PlatformAdminSmsRepository(db).CountIssuedAsync(now.AddDays(-30), now, CancellationToken.None);

        Assert.Equal(2, count);
    }

    [Fact]
    public async Task ReturnsZero_WhenNothingWasIssuedInTheWindow()
    {
        using var db = CreateDb();
        var now = DateTimeOffset.UtcNow;

        var count = await new PlatformAdminSmsRepository(db).CountIssuedAsync(now.AddDays(-30), now, CancellationToken.None);

        Assert.Equal(0, count);
    }
}
