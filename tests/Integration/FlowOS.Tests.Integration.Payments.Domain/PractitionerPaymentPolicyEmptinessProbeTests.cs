// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

/// <summary>#11745 — the per-probe non-zero control the registry-completeness test names, on a real PostgreSQL.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class PractitionerPaymentPolicyEmptinessProbeTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_practitioner_probe_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new PaymentsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task ReturnsNonZero_ForAnActorWhoSetPaymentRules()
    {
        var actorId = PlatformActorId.New();
        await using var db = new PaymentsDbContext(Options());
        var policy = PractitionerPaymentPolicy.Create(actorId, DateTimeOffset.UnixEpoch);
        policy.Set(null, false, DateTimeOffset.UnixEpoch);
        db.PractitionerPaymentPolicies.Add(policy);
        await db.SaveChangesAsync();

        var answer = await new PractitionerPaymentPolicyEmptinessProbe(db).ProbeAsync(actorId, default);

        Assert.Equal(ProbeAnswer.NonZero, answer);
    }

    [Fact]
    public async Task ReturnsZero_ForAnActorWhoSetNothing()
    {
        await using var db = new PaymentsDbContext(Options());

        var answer = await new PractitionerPaymentPolicyEmptinessProbe(db).ProbeAsync(PlatformActorId.New(), default);

        Assert.Equal(ProbeAnswer.Zero, answer);
    }
}
