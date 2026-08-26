// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// DEC-095/ADR-0019 (#4545) rekeyed credential encryption from TenantId to ConnectionOwner. A
// DataProtection purpose participates in key derivation, so it is not a label: changing the string
// silently makes every credential already stored under the old one undecryptable. Nothing fails at
// deploy time — the first symptom is a studio's live payment rail throwing on its next charge, with the
// plaintext unrecoverable.
//
// So this file does NOT test that encryption round-trips (that would pass under any purpose, including
// a changed one — the same instrument that cannot say "no"). It pins the studio purpose to its literal
// pre-#4545 value by producing a ciphertext the OLD way and decrypting it the NEW way.
public sealed class CredentialPurposeCompatibilityTests
{
    // The exact expression that shipped before #4545:
    // _dataProtectionProvider.CreateProtector($"FlowOS.Payments.Credentials.{tenantId.Value}")
    private static string LegacyStudioPurpose(TenantId tenantId) => $"FlowOS.Payments.Credentials.{tenantId.Value}";

    private static (DataProtectionCredentialEncryptionService Service, IDataProtectionProvider Provider) Build()
    {
        var provider = new ServiceCollection()
            .AddDataProtection()
            .Services
            .BuildServiceProvider()
            .GetRequiredService<IDataProtectionProvider>();
        return (new DataProtectionCredentialEncryptionService(provider), provider);
    }

    [Fact]
    public void ACredentialStoredBeforeTheOwnerRekey_StillDecrypts()
    {
        var (service, provider) = Build();
        var tenantId = TenantId.New();

        var storedTheOldWay = provider.CreateProtector(LegacyStudioPurpose(tenantId)).Protect("liqpay-private-key");

        var recovered = service.Decrypt(storedTheOldWay, ConnectionOwner.Studio(tenantId));

        Assert.Equal("liqpay-private-key", recovered);
    }

    // The control that makes the test above evidence rather than a coincidence: if the purpose were
    // ignored entirely, the assertion above would pass no matter what this class did. A DIFFERENT
    // tenant's purpose must fail to unprotect the same ciphertext.
    [Fact]
    public void TheSameCiphertextUnderAnotherStudio_DoesNotDecrypt()
    {
        var (service, provider) = Build();
        var tenantId = TenantId.New();

        var storedTheOldWay = provider.CreateProtector(LegacyStudioPurpose(tenantId)).Protect("liqpay-private-key");

        Assert.ThrowsAny<Exception>(() => service.Decrypt(storedTheOldWay, ConnectionOwner.Studio(TenantId.New())));
    }

    // A practitioner and a studio can hold the same Guid — they are separate identity spaces. If the
    // purpose keyed on Owner.Id alone, they would share a derivation key, which is the cross-owner leak
    // the purpose exists to prevent wearing a different name.
    [Fact]
    public void APractitionerAndAStudioSharingAGuid_DoNotShareAKey()
    {
        var (service, _) = Build();
        var shared = Guid.NewGuid();
        var studio = ConnectionOwner.Studio(new TenantId(shared));
        var practitioner = ConnectionOwner.Practitioner(PlatformActorId.From(shared));

        Assert.Equal(studio.Id, practitioner.Id);

        var studioCipher = service.Encrypt("studio-secret", studio);

        Assert.ThrowsAny<Exception>(() => service.Decrypt(studioCipher, practitioner));
    }

    [Fact]
    public void APractitionersCredential_RoundTrips()
    {
        var (service, _) = Build();
        var owner = ConnectionOwner.Practitioner(PlatformActorId.New());

        Assert.Equal("mono-token", service.Decrypt(service.Encrypt("mono-token", owner), owner));
    }
}
