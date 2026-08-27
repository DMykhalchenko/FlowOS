using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.Events;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using Xunit;

namespace FlowOS.Tests.Unit.Leasing.Domain;

// #4625 / DEC-096. What these pin is the shape of an obligation the platform RECORDS and never moves:
// the landlord owns the row, the payer may be someone with no tenant at all, and every way out of Due
// is a single, once-only transition.
public sealed class RentChargeTests
{
    private static readonly TenantId Landlord = TenantId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly HostLeaseId Lease = HostLeaseId.New();
    private static readonly DateTimeOffset Now = new(2026, 8, 28, 9, 0, 0, TimeSpan.Zero);

    private const string Occurrence = "slot-2a1a5f7e-0d2e-4c9f-9d4a-6f1d0e6f9c31";

    private static RentCharge Record(long amountKopecks = 50_000) =>
        RentCharge.Record(Landlord, RentPayer.Practitioner(Teacher), Lease, Occurrence, amountKopecks, Now);

    [Fact]
    public void Record_IsOwnedByTheLandlordAndOwedByThePayer()
    {
        var charge = Record();

        Assert.Equal(Landlord, charge.TenantId);
        Assert.Equal(RentPayer.Practitioner(Teacher), charge.Payer);
        Assert.Equal(RentChargeStatus.Due, charge.Status);
        Assert.Equal(Occurrence, charge.OccurrenceRef);
        Assert.Equal(Lease, charge.LeaseId);
        Assert.Equal(50_000, charge.AmountKopecks);
        Assert.Equal(Now, charge.RecordedAt);
    }

    [Fact]
    public void Record_RaisesRentChargeRecorded()
    {
        var recorded = Assert.IsType<RentChargeRecorded>(Assert.Single(Record().DomainEvents));

        Assert.Equal(Landlord, recorded.TenantId);
        Assert.Equal(Occurrence, recorded.OccurrenceRef);
        Assert.Equal(50_000, recorded.AmountKopecks);
    }

    [Fact]
    public void Record_Refuses_WhenPayerIsUnowned()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            RentCharge.Record(Landlord, default, Lease, Occurrence, 50_000, Now));

        Assert.Equal("rent_charge.payer_required", error.Message);
    }

    // A studio does not rent its own hall from itself: the row would assert nothing, and nothing
    // downstream could tell it from a real inter-studio rental.
    [Fact]
    public void Record_Refuses_WhenTheStudioPayerIsTheLandlordItself()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            RentCharge.Record(Landlord, RentPayer.Studio(Landlord), Lease, Occurrence, 50_000, Now));

        Assert.Equal("rent_charge.payer_is_the_landlord", error.Message);
    }

    // A DIFFERENT studio renting a hall is legitimate — the payer is only constrained in the one
    // direction above.
    [Fact]
    public void Record_Allows_AnotherStudioAsPayer()
    {
        var otherStudio = TenantId.New();

        var charge = RentCharge.Record(Landlord, RentPayer.Studio(otherStudio), Lease, Occurrence, 50_000, Now);

        Assert.Equal(RentPayer.Studio(otherStudio), charge.Payer);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Record_Refuses_WhenAmountIsNotPositive(long amountKopecks)
    {
        var error = Assert.Throws<InvalidOperationException>(() => Record(amountKopecks));

        Assert.Equal("rent_charge.amount_must_be_positive", error.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Record_Refuses_WhenOccurrenceRefIsBlank(string occurrenceRef)
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            RentCharge.Record(Landlord, RentPayer.Practitioner(Teacher), Lease, occurrenceRef, 50_000, Now));

        Assert.Equal("rent_charge.occurrence_ref_required", error.Message);
    }

    [Fact]
    public void Settle_MarksSettledAndRaisesTheEvent()
    {
        var charge = Record();
        charge.ClearDomainEvents();

        charge.Settle(Now.AddDays(1));

        Assert.Equal(RentChargeStatus.Settled, charge.Status);
        Assert.Equal(Now.AddDays(1), charge.SettledAt);
        var settled = Assert.IsType<RentChargeSettled>(Assert.Single(charge.DomainEvents));
        Assert.Equal(50_000, settled.AmountKopecks);
    }

    // The waiver keeps the amount that was given up visible — it is a 100% discount, not a charge that
    // never existed.
    [Fact]
    public void Waive_KeepsTheAmountAndRecordsTheReason()
    {
        var charge = Record();
        charge.ClearDomainEvents();

        charge.Waive("related_party", Now.AddDays(1));

        Assert.Equal(RentChargeStatus.Waived, charge.Status);
        Assert.Equal("related_party", charge.TerminalReasonCode);
        Assert.Equal(50_000, charge.AmountKopecks);
        var waived = Assert.IsType<RentChargeWaived>(Assert.Single(charge.DomainEvents));
        Assert.Equal("related_party", waived.ReasonCode);
    }

    [Fact]
    public void Cancel_MarksCancelledAndRecordsTheReason()
    {
        var charge = Record();
        charge.ClearDomainEvents();

        charge.Cancel("occurrence_cancelled", Now.AddDays(1));

        Assert.Equal(RentChargeStatus.Cancelled, charge.Status);
        Assert.Equal("occurrence_cancelled", charge.TerminalReasonCode);
        Assert.IsType<RentChargeCancelled>(Assert.Single(charge.DomainEvents));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void WaiveAndCancel_Refuse_WhenTheReasonCodeIsBlank(string reasonCode)
    {
        Assert.Equal("rent_charge.reason_code_required",
            Assert.Throws<InvalidOperationException>(() => Record().Waive(reasonCode, Now)).Message);
        Assert.Equal("rent_charge.reason_code_required",
            Assert.Throws<InvalidOperationException>(() => Record().Cancel(reasonCode, Now)).Message);
    }

    [Fact]
    public void EveryTerminalTransition_HappensOnceAndOnlyFromDue()
    {
        foreach (var advance in new Action<RentCharge>[]
                 {
                     c => c.Settle(Now),
                     c => c.Waive("related_party", Now),
                     c => c.Cancel("occurrence_cancelled", Now),
                 })
        {
            var charge = Record();
            advance(charge);

            Assert.Equal("rent_charge.already_terminal",
                Assert.Throws<InvalidOperationException>(() => charge.Settle(Now)).Message);
            Assert.Equal("rent_charge.already_terminal",
                Assert.Throws<InvalidOperationException>(() => charge.Waive("r", Now)).Message);
            Assert.Equal("rent_charge.already_terminal",
                Assert.Throws<InvalidOperationException>(() => charge.Cancel("r", Now)).Message);
        }
    }

    // DEC-096: overdue is a READING of Due plus a date, never a stored state — so the enum must not
    // grow one, and its numbering is append-only because EF persists it by ordinal.
    [Fact]
    public void Status_HasExactlyTheFourDecidedStates_WithFixedNumbers()
    {
        Assert.Equal(0, (int)RentChargeStatus.Due);
        Assert.Equal(1, (int)RentChargeStatus.Settled);
        Assert.Equal(2, (int)RentChargeStatus.Waived);
        Assert.Equal(3, (int)RentChargeStatus.Cancelled);
        Assert.Equal(4, Enum.GetValues<RentChargeStatus>().Length);
    }
}
