using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Aggregates;

// #3239 (Epic #3237) — a studio's "free/discounted trial class for newcomers" opt-in. A SINGLETON per
// tenant, exactly like the sibling TenantPaymentPolicy (#2949): TenantId is its identity, no surrogate id,
// and an absent row ⇒ the caller reads "disabled" (GetTrialClassPolicyQuery defaults it), so a studio that
// never touched the setting simply offers no trial. Enabled + Mode are separate: a studio can have a mode
// configured but the offer switched off. DiscountedPriceKopecks is stored for the Discounted mode but is not
// yet CHARGED here — the server-authoritative discounted price is applied in Feature B; this slice honours Free.
public sealed class TenantTrialPolicy : ITenantOwned
{
    public TenantId TenantId { get; private set; }
    public bool Enabled { get; private set; }
    public TrialPricingMode Mode { get; private set; }

    // The provider-set reduced price for Discounted mode, in kopecks. Null for Free mode (enforced below).
    public long? DiscountedPriceKopecks { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    // Required by EF Core for materialization.
    private TenantTrialPolicy() { }

    private TenantTrialPolicy(TenantId tenantId, bool enabled, TrialPricingMode mode, long? discountedPriceKopecks, DateTimeOffset now)
    {
        TenantId = tenantId;
        Enabled = enabled;
        Mode = mode;
        DiscountedPriceKopecks = discountedPriceKopecks;
        UpdatedAt = now;
    }

    public static TenantTrialPolicy Create(TenantId tenantId, bool enabled, TrialPricingMode mode, long? discountedPriceKopecks, DateTimeOffset now)
    {
        Validate(mode, discountedPriceKopecks);
        return new TenantTrialPolicy(tenantId, enabled, mode, discountedPriceKopecks, now);
    }

    public void Set(bool enabled, TrialPricingMode mode, long? discountedPriceKopecks, DateTimeOffset now)
    {
        Validate(mode, discountedPriceKopecks);
        Enabled = enabled;
        Mode = mode;
        DiscountedPriceKopecks = discountedPriceKopecks;
        UpdatedAt = now;
    }

    // The two modes are mutually exclusive on the price field: Discounted needs a positive price to charge,
    // Free must carry none (a stored price under Free would be a silent, un-charged lie). Validated on both
    // Create and Set so an invalid policy can never be persisted, whatever the enabled flag.
    private static void Validate(TrialPricingMode mode, long? discountedPriceKopecks)
    {
        if (mode == TrialPricingMode.Discounted && discountedPriceKopecks is null or <= 0)
            throw new InvalidOperationException("trial.discounted_price_required");
        if (mode == TrialPricingMode.Free && discountedPriceKopecks is not null)
            throw new InvalidOperationException("trial.free_mode_forbids_price");
    }
}
