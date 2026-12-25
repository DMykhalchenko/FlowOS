// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.SignInProviders;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

/// <summary>
/// DEC-321 (#7585) — the Platform module's two reads behind /platform/integrations over a real PostgreSQL: how many ACTIVE spaces enabled a
/// sign-in provider (a suspended space shows no door, so it is not counted), and when the newest SMS code was issued.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class PlatformProvidersOperatorReadTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"platform_providers_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseFromTemplateAsync(databaseName, PlatformDatabaseTemplate.Key, PlatformDatabaseTemplate.MigrateAsync);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private PlatformDbContext Db() =>
        new(new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
            .Options);

    private static Tenant Space(bool google, bool facebook, bool suspended = false)
    {
        var tenant = Tenant.Create(TenantId.New(), "Простір", $"space-{Guid.NewGuid():N}");
        tenant.SetGoogleSignInEnabled(google);
        tenant.SetFacebookSignInEnabled(facebook);
        if (suspended)
            tenant.Suspend("operator", "a suspended space shows no door", Now);
        return tenant;
    }

    [Fact]
    public async Task CountsTheActiveSpacesThatEnabledTheProvider_AndHasNoCountForTelegram()
    {
        await using (var db = Db())
        {
            db.Tenants.AddRange(
                Space(google: true, facebook: true),
                Space(google: true, facebook: false),
                Space(google: false, facebook: true),
                Space(google: true, facebook: true, suspended: true));
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var repository = new PlatformAdminSignInProviderRepository(read);

        Assert.Equal(2, await repository.CountActiveSpacesEnabledAsync(SignInProviderKind.Google, default));
        Assert.Equal(2, await repository.CountActiveSpacesEnabledAsync(SignInProviderKind.Facebook, default));
        Assert.Null(await repository.CountActiveSpacesEnabledAsync(SignInProviderKind.Telegram, default));
    }

    [Fact]
    public async Task TheNewestSmsCode_IsTheProvidersLastEvent_AndNoneMeansNull()
    {
        await using (var empty = Db())
            Assert.Null(await new PlatformAdminSmsRepository(empty).LastIssuedAtAsync(default));

        await using (var db = Db())
        {
            db.PhoneVerificationCodes.AddRange(
                PhoneVerificationCode.Issue(AccountPhoneKey.Create("+380671112233"), PhoneOtpPurpose.PhoneOwnership, "123456", Now.AddHours(-3)),
                PhoneVerificationCode.Issue(AccountPhoneKey.Create("+380671112244"), PhoneOtpPurpose.PhoneOwnership, "654321", Now.AddMinutes(-4)));
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        Assert.Equal(Now.AddMinutes(-4), await new PlatformAdminSmsRepository(read).LastIssuedAtAsync(default));
    }
}
