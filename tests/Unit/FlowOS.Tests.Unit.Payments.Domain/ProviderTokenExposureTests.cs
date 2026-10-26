using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// INV-PAY-006 — a ProviderToken is never exposed through a string, a log line or a domain event.
public sealed class ProviderTokenExposureTests
{
    private const string Secret = "tok_4f9c2a77-very-secret";

    [Fact]
    public void ToString_IsRedacted()
        => Assert.Equal("[REDACTED]", new ProviderToken(Secret).ToString());

    [Fact]
    public void Interpolation_DoesNotLeakTheValue()
        => Assert.DoesNotContain(Secret, $"token={new ProviderToken(Secret)}");

    [Fact]
    public void TheAggregateAsAWhole_PrintedOrEventedNeverCarriesTheToken()
    {
        var now = new DateTimeOffset(2026, 10, 26, 9, 0, 0, TimeSpan.Zero);
        var method = StoredPaymentMethod.Save(
            TenantId.New(), PaymentClientId.ForCrmClient(Guid.NewGuid()), PaymentProvider.Monobank,
            new ProviderToken(Secret), "hash-1", new MaskedCardDisplay("Visa", "1902", null, null), now);
        method.Revoke(now);
        method.EraseToken(now);

        Assert.DoesNotContain(Secret, method.ProviderToken.ToString());
        Assert.NotEmpty(method.DomainEvents);
        Assert.All(method.DomainEvents, e => Assert.DoesNotContain(Secret, e.ToString()));
    }
}
