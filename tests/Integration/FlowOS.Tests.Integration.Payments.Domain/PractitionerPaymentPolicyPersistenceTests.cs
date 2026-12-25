// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// #11745 — a teacher's own payment rules on a real PostgreSQL: the migration creates the table, a null survives the round trip as «not set» (it is not a value), and the row is keyed by the person alone.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class PractitionerPaymentPolicyPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_practitioner_policy_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new PaymentsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(_connectionString).Options;

    private async Task SetAsync(PlatformActorId actor, PaymentTimingPolicy? timing, bool? cash)
    {
        await using var ctx = new PaymentsDbContext(Options());
        await new SetPractitionerPaymentPolicyHandler(new PractitionerPaymentPolicyRepository(ctx), TimeProvider.System)
            .HandleAsync(new SetPractitionerPaymentPolicyCommand(actor, timing, cash), CancellationToken.None);
    }

    private async Task<PractitionerPaymentPolicyView> ReadAsync(PlatformActorId actor)
    {
        await using var ctx = new PaymentsDbContext(Options());
        return await new GetPractitionerPaymentPolicyQueryHandler(new PractitionerPaymentPolicyRepository(ctx))
            .HandleAsync(new GetPractitionerPaymentPolicyQuery(actor), CancellationToken.None);
    }

    [Fact]
    public async Task WhatWasSet_ComesBackFromTheDatabase_AndANullStaysNotSet()
    {
        var teacher = PlatformActorId.New();

        await SetAsync(teacher, PaymentTimingPolicy.Required, null);

        var view = await ReadAsync(teacher);
        Assert.Equal(PaymentTimingPolicy.Required, view.TimingPolicy);
        Assert.Null(view.CashAccepted);
    }

    [Fact]
    public async Task SettingAgain_ChangesTheSameRow_AndAnotherTeacherIsNotTouched()
    {
        var teacher = PlatformActorId.New();
        var other = PlatformActorId.New();
        await SetAsync(teacher, PaymentTimingPolicy.Required, false);

        await SetAsync(teacher, null, true);

        var view = await ReadAsync(teacher);
        Assert.Null(view.TimingPolicy);
        Assert.True(view.CashAccepted);
        Assert.Equal(PractitionerPaymentPolicyView.NothingSet, await ReadAsync(other));
        await using var ctx = new PaymentsDbContext(Options());
        Assert.Equal(1, await ctx.PractitionerPaymentPolicies.CountAsync(p => p.ActorId == teacher));
    }
}
