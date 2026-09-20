// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Leasing.Domain;

// #4625 / DEC-096, against a REAL database because the three things worth checking here cannot be seen
// anywhere else: that the migration actually creates the schema, that the payer subject survives a
// round-trip as two columns rather than a mangled complex value, and that the one-charge-per-occurrence
// rule is held by an index and not only by a read the outbox can race.
[Trait("Category", "RequiresContainer")]
[Collection(LeasingPostgresCollection.Name)]
public sealed class RentChargePersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly TenantId Landlord = TenantId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly HostLeaseId Lease = HostLeaseId.New();

    private const string Occurrence = "slot-9c2b1f66-7f4e-4f0a-9e6b-2f7a0d15c3aa";

    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        var databaseName = $"leasing_rent_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new LeasingDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private DbContextOptions<LeasingDbContext> Options() =>
        new DbContextOptionsBuilder<LeasingDbContext>().UseNpgsql(_connectionString).Options;

    private static RentCharge Charge(string occurrenceRef = Occurrence) =>
        RentCharge.Record(Landlord, RentPayer.Practitioner(Teacher), Lease, occurrenceRef, 50_000, DateTimeOffset.UtcNow);

    [Fact]
    public async Task ARecordedCharge_RoundTripsWithBothHalvesOfItsPayer()
    {
        await using (var ctx = new LeasingDbContext(Options()))
        {
            ctx.RentCharges.Add(Charge());
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new LeasingDbContext(Options()))
        {
            var stored = await ctx.RentCharges.SingleAsync();

            Assert.Equal(Landlord, stored.TenantId);
            Assert.Equal(RentPayerKind.Practitioner, stored.Payer.Kind);
            Assert.Equal(Teacher.Value, stored.Payer.Id);
            Assert.Equal(Lease, stored.LeaseId);
            Assert.Equal(RentChargeStatus.Due, stored.Status);
            Assert.Equal(50_000, stored.AmountKopecks);
        }

        // The kind is a STRING column, so a reader tracing a charge back to the connection a settlement
        // ran through compares the same word Payments writes — not two integers that happen to agree.
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT payer_kind FROM leasing.rent_charges", connection);
        Assert.Equal("Practitioner", (string?)await command.ExecuteScalarAsync());
    }

    // The landlord attests the money arrived, and the attestation is what persists.
    [Fact]
    public async Task SettleRentChargeHandler_MarksTheStoredRowSettled()
    {
        RentChargeId id;
        await using (var ctx = new LeasingDbContext(Options()))
        {
            var charge = Charge();
            ctx.RentCharges.Add(charge);
            await ctx.SaveChangesAsync();
            id = charge.Id;
        }

        await using (var ctx = new LeasingDbContext(Options()))
        {
            var handler = new SettleRentChargeHandler(new RentChargeRepository(ctx), TimeProvider.System);
            await handler.HandleAsync(new SettleRentChargeCommand(Landlord, id), CancellationToken.None);
        }

        await using (var ctx = new LeasingDbContext(Options()))
        {
            var stored = await ctx.RentCharges.SingleAsync();
            Assert.Equal(RentChargeStatus.Settled, stored.Status);
            Assert.NotNull(stored.SettledAt);
        }
    }

    // #4642's UI wraps SettleRentChargeHandler/WaiveRentChargeHandler in RentChargeClient, but the client
    // adds no domain logic of its own — it opens a scope and calls straight through. The real risk this PR
    // introduces a UI KEY for is entirely at this layer: does the tenant-scoped FindAsync actually find the
    // row, and does RentCharge.Waive genuinely not throw rent_charge.already_terminal on a fresh Due row?
    // A bUnit test with a fake client cannot answer either question — it only proves the fake was called
    // (component-canon §6b's named failure, #2520: a key offered and then refused). This is Settle's
    // sibling above, run against the real repository and a real database for the same reason that one is.
    [Fact]
    public async Task WaiveRentChargeHandler_MarksTheStoredRowWaivedWithReason()
    {
        RentChargeId id;
        await using (var ctx = new LeasingDbContext(Options()))
        {
            var charge = Charge();
            ctx.RentCharges.Add(charge);
            await ctx.SaveChangesAsync();
            id = charge.Id;
        }

        await using (var ctx = new LeasingDbContext(Options()))
        {
            var handler = new WaiveRentChargeHandler(new RentChargeRepository(ctx), TimeProvider.System);
            await handler.HandleAsync(new WaiveRentChargeCommand(Landlord, id, "first_month_gift"), CancellationToken.None);
        }

        await using (var ctx = new LeasingDbContext(Options()))
        {
            var stored = await ctx.RentCharges.SingleAsync();
            Assert.Equal(RentChargeStatus.Waived, stored.Status);
            Assert.Equal("first_month_gift", stored.TerminalReasonCode);
            Assert.NotNull(stored.WaivedAt);
        }
    }

    // The row is the landlord's receivable, so another tenant asking for it by id gets nothing — the
    // repository's predicate is the isolation, exactly as it is for a payment provider connection.
    [Fact]
    public async Task AnotherTenant_CannotSettleThisLandlordsCharge()
    {
        RentChargeId id;
        await using (var ctx = new LeasingDbContext(Options()))
        {
            var charge = Charge();
            ctx.RentCharges.Add(charge);
            await ctx.SaveChangesAsync();
            id = charge.Id;
        }

        await using (var ctx = new LeasingDbContext(Options()))
        {
            var handler = new SettleRentChargeHandler(new RentChargeRepository(ctx), TimeProvider.System);

            var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                handler.HandleAsync(new SettleRentChargeCommand(TenantId.New(), id), CancellationToken.None));

            Assert.Equal("rent_charge.not_found", error.Message);
        }
    }

    // The outbox delivers at least once, so two redeliveries can both pass the handler's find-first read.
    // The index is what actually holds "one charge per rented occurrence".
    [Fact]
    public async Task ASecondChargeForTheSameOccurrence_ViolatesTheUniqueIndex()
    {
        await using (var ctx = new LeasingDbContext(Options()))
        {
            ctx.RentCharges.Add(Charge());
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new LeasingDbContext(Options()))
        {
            ctx.RentCharges.Add(Charge());

            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => ctx.SaveChangesAsync());
            Assert.Contains("uq_rent_charges_tenant_occurrence_ref",
                ex.InnerException?.Message ?? ex.Message, StringComparison.Ordinal);
        }

        // A DIFFERENT landlord may charge for a ref of its own: the rule is per tenant, not global.
        await using (var ctx = new LeasingDbContext(Options()))
        {
            ctx.RentCharges.Add(RentCharge.Record(
                TenantId.New(), RentPayer.Practitioner(Teacher), Lease, Occurrence, 50_000, DateTimeOffset.UtcNow));
            await ctx.SaveChangesAsync();
        }
    }

    // And the handler itself is idempotent, so the ordinary redelivery never reaches that index.
    [Fact]
    public async Task RecordRentChargeHandler_ReturnsTheExistingChargeOnRedelivery()
    {
        var command = new RecordRentChargeCommand(
            Landlord, RentPayer.Practitioner(Teacher), Lease, Occurrence, 50_000);

        RentChargeId first;
        await using (var ctx = new LeasingDbContext(Options()))
        {
            var handler = new RecordRentChargeHandler(new RentChargeRepository(ctx), TimeProvider.System);
            first = (await handler.HandleAsync(command, CancellationToken.None)).Id;
        }

        await using (var ctx = new LeasingDbContext(Options()))
        {
            var handler = new RecordRentChargeHandler(new RentChargeRepository(ctx), TimeProvider.System);
            var second = await handler.HandleAsync(command, CancellationToken.None);

            Assert.Equal(first, second.Id);
            Assert.Equal(1, await ctx.RentCharges.CountAsync());
        }
    }

    // Owned by the migration rather than the model, because EF cannot index the members of a complex
    // property — so nothing but this assertion would notice it going missing.
    [Fact]
    public async Task ThePayerIndexExists()
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT indexdef FROM pg_indexes WHERE schemaname = 'leasing' AND indexname = 'ix_rent_charges_payer'",
            connection);

        var definition = (string?)await command.ExecuteScalarAsync();

        Assert.NotNull(definition);
        Assert.Contains("payer_kind", definition, StringComparison.Ordinal);
        Assert.Contains("payer_id", definition, StringComparison.Ordinal);
    }

    // #5952 — the rent half of the «Оплати» ring badge. `Due` is the whole predicate: overdue is a
    // READING of Due plus the clock rather than a stored fact (DEC-096), so there is nothing narrower to
    // count, and every other status has been answered by somebody.
    [Fact]
    public async Task DueCount_CountsWhatIsStillOwedToThisLandlordOnly()
    {
        var otherLandlord = TenantId.New();

        await using (var ctx = new LeasingDbContext(Options()))
        {
            ctx.RentCharges.Add(Charge("slot-due-1"));
            ctx.RentCharges.Add(Charge("slot-due-2"));

            // Answered, each in its own way — none of them is owed any more.
            var settled = Charge("slot-settled");
            settled.Settle(DateTimeOffset.UtcNow);
            ctx.RentCharges.Add(settled);

            var waived = Charge("slot-waived");
            waived.Waive("landlord.goodwill", DateTimeOffset.UtcNow);
            ctx.RentCharges.Add(waived);

            var cancelled = Charge("slot-cancelled");
            cancelled.Cancel("occurrence.cancelled", DateTimeOffset.UtcNow);
            ctx.RentCharges.Add(cancelled);

            // Another venue's receivable — the control.
            ctx.RentCharges.Add(RentCharge.Record(
                otherLandlord, RentPayer.Practitioner(Teacher), Lease, "slot-foreign", 50_000, DateTimeOffset.UtcNow));

            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new LeasingDbContext(Options()))
        {
            var repository = new RentChargeRepository(ctx);

            Assert.Equal(2, await repository.CountDueForLandlordAsync(Landlord, CancellationToken.None));
            Assert.Equal(1, await repository.CountDueForLandlordAsync(otherLandlord, CancellationToken.None));
            Assert.Equal(0, await repository.CountDueForLandlordAsync(TenantId.New(), CancellationToken.None));
        }
    }
}
