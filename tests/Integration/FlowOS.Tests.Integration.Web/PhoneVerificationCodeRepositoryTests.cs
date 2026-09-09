// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #5297 — FindLatestAsync's <c>ThenByDescending(Id)</c> tiebreaker, isolated from the door's
/// HTTP-level fallback behaviour. <see cref="PhoneRecoveryDoorTests"/>'s own tie test deliberately
/// does NOT assert which of two tied codes wins — asserting a specific winner there would depend on
/// which of two <c>Guid.NewGuid()</c> values sorts higher, a coin flip baked into the test itself —
/// which means it cannot prove this clause does anything. Confirmed by mutation (Zenbook, reviewing
/// PR #5298): deleting <c>ThenByDescending(Id)</c> left every test in that file green.
///
/// This test forces the tiebreak's INPUT via EF's <c>Entry(...).Property(...)</c> (the same technique
/// <c>OutboxDrainerTests</c> already uses to force a private-setter field) rather than trusting
/// <see cref="PhoneVerificationCode.Issue"/>'s own <c>Guid.NewGuid()</c> — so the expected winner is
/// known up front, not computed after the fact from whatever the runtime happened to generate.
/// </summary>
public sealed class PhoneVerificationCodeRepositoryTests
{
    private static PlatformDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<PlatformDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    [Fact]
    public async Task FindLatestAsync_OnATimestampTie_BreaksByTheHigherId()
    {
        using var db = CreateDb();
        var repo = new PhoneVerificationCodeRepository(db);
        var phone = AccountPhoneKey.Create("+380671234598");
        var tiedInstant = DateTimeOffset.UtcNow;

        var lowerId = PhoneVerificationCode.Issue(phone, PhoneOtpPurpose.PhoneOwnership, "111111", tiedInstant);
        await repo.AddAsync(lowerId, CancellationToken.None);
        db.Entry(lowerId).Property(nameof(PhoneVerificationCode.Id)).CurrentValue =
            Guid.Parse("00000000-0000-0000-0000-000000000001");

        var higherId = PhoneVerificationCode.Issue(phone, PhoneOtpPurpose.PhoneOwnership, "222222", tiedInstant);
        await repo.AddAsync(higherId, CancellationToken.None);
        db.Entry(higherId).Property(nameof(PhoneVerificationCode.Id)).CurrentValue =
            Guid.Parse("00000000-0000-0000-0000-000000000002");

        // Inserted in ID order too, deliberately: a stable OrderBy with no tiebreaker at all would
        // return whichever row was added FIRST when their CreatedAtUtc ties — which for this insertion
        // order is the lower-Id row. Asserting the HIGHER-Id row wins is what a removed
        // ThenByDescending(Id) fails to reproduce, rather than something insertion order alone explains.
        await repo.SaveChangesAsync(CancellationToken.None);

        var result = await repo.FindLatestAsync(phone, PhoneOtpPurpose.PhoneOwnership, CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("222222", result!.Code);
    }

    // #5413 — the defect itself: FindLatestAsync used to be keyed on Phone alone, so a code minted for
    // one flow could be shadowed, as "latest for this phone", by an unrelated code a DIFFERENT flow
    // mints for the same number afterward. Two independent purposes must be able to hold live codes
    // for the same phone at once without either one seeing the other's row.
    [Fact]
    public async Task FindLatestAsync_IsScopedByPurpose_SoADifferentFlowsNewerCodeNeverShadowsIt()
    {
        using var db = CreateDb();
        var repo = new PhoneVerificationCodeRepository(db);
        var phone = AccountPhoneKey.Create("+380671234599");
        var earlier = DateTimeOffset.UtcNow;
        var later = earlier.AddSeconds(1);

        var accountKeyChangeCode = PhoneVerificationCode.Issue(
            phone, PhoneOtpPurpose.AccountKeyPhoneChange, "111111", earlier);
        await repo.AddAsync(accountKeyChangeCode, CancellationToken.None);

        // A newer code for the SAME phone, minted afterward by an unrelated flow (e.g. someone else's
        // ordinary sign-in traffic for a number they don't yet own) — this must not become "latest" for
        // the account-key-change purpose.
        var phoneOwnershipCode = PhoneVerificationCode.Issue(
            phone, PhoneOtpPurpose.PhoneOwnership, "222222", later);
        await repo.AddAsync(phoneOwnershipCode, CancellationToken.None);
        await repo.SaveChangesAsync(CancellationToken.None);

        var result = await repo.FindLatestAsync(phone, PhoneOtpPurpose.AccountKeyPhoneChange, CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("111111", result!.Code);
    }
}
