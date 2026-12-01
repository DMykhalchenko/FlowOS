// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

file sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

file sealed class InMemoryPractitionerPolicies : IPractitionerPaymentPolicyRepository
{
    public Dictionary<PlatformActorId, PractitionerPaymentPolicy> Rows { get; } = [];

    public Task<PractitionerPaymentPolicy?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => Task.FromResult(Rows.GetValueOrDefault(actorId));

    public Task AddAsync(PractitionerPaymentPolicy policy, CancellationToken cancellationToken)
    {
        Rows[policy.ActorId] = policy;
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

// #11745 (owner, 2026-11-30) — a teacher's own payment rules; null is «not set», the studio's governs.
public sealed class PractitionerPaymentPolicyTests
{
    private static readonly TimeProvider Clock = new FixedClock(new DateTimeOffset(2026, 11, 30, 9, 0, 0, TimeSpan.Zero));
    private static readonly PlatformActorId Teacher = PlatformActorId.New();

    [Fact]
    public async Task NoRow_ReadsAsNothingSet()
    {
        var view = await new GetPractitionerPaymentPolicyQueryHandler(new InMemoryPractitionerPolicies())
            .HandleAsync(new GetPractitionerPaymentPolicyQuery(Teacher), CancellationToken.None);

        Assert.Null(view.TimingPolicy);
        Assert.Null(view.CashAccepted);
    }

    [Fact]
    public async Task Set_CreatesTheRow_AndTheQueryReadsWhatWasSet()
    {
        var policies = new InMemoryPractitionerPolicies();

        await new SetPractitionerPaymentPolicyHandler(policies, Clock)
            .HandleAsync(new SetPractitionerPaymentPolicyCommand(Teacher, PaymentTimingPolicy.Required, false), CancellationToken.None);
        var view = await new GetPractitionerPaymentPolicyQueryHandler(policies)
            .HandleAsync(new GetPractitionerPaymentPolicyQuery(Teacher), CancellationToken.None);

        Assert.Equal(PaymentTimingPolicy.Required, view.TimingPolicy);
        Assert.False(view.CashAccepted);
        Assert.Equal(Clock.GetUtcNow(), policies.Rows[Teacher].UpdatedAt);
    }

    // Each rule stands alone: she may set the timing and leave cash to the studio.
    [Fact]
    public async Task Set_OneRuleOnly_LeavesTheOtherNotSet()
    {
        var policies = new InMemoryPractitionerPolicies();

        await new SetPractitionerPaymentPolicyHandler(policies, Clock)
            .HandleAsync(new SetPractitionerPaymentPolicyCommand(Teacher, PaymentTimingPolicy.Optional, null), CancellationToken.None);

        Assert.Equal(PaymentTimingPolicy.Optional, policies.Rows[Teacher].TimingPolicy);
        Assert.Null(policies.Rows[Teacher].CashAccepted);
    }

    // Null puts a rule back to «not set»: the studio's governs again, and an existing row changes in place.
    [Fact]
    public async Task Set_Null_PutsARuleBackToNotSet_AndIsIdempotent()
    {
        var policies = new InMemoryPractitionerPolicies();
        var handler = new SetPractitionerPaymentPolicyHandler(policies, Clock);
        await handler.HandleAsync(new SetPractitionerPaymentPolicyCommand(Teacher, PaymentTimingPolicy.Required, true), CancellationToken.None);

        await handler.HandleAsync(new SetPractitionerPaymentPolicyCommand(Teacher, null, true), CancellationToken.None);
        await handler.HandleAsync(new SetPractitionerPaymentPolicyCommand(Teacher, null, true), CancellationToken.None);

        var row = Assert.Single(policies.Rows).Value;
        Assert.Null(row.TimingPolicy);
        Assert.True(row.CashAccepted);
    }

    [Fact]
    public void ARulesThatIsNotAPolicy_IsRefused()
    {
        var row = PractitionerPaymentPolicy.Create(Teacher, Clock.GetUtcNow());

        var error = Assert.Throws<InvalidOperationException>(() => row.Set((PaymentTimingPolicy)99, null, Clock.GetUtcNow()));

        Assert.Equal("payment.timing_policy_invalid", error.Message);
    }

    [Fact]
    public async Task TwoTeachers_AreIsolated()
    {
        var policies = new InMemoryPractitionerPolicies();
        var other = PlatformActorId.New();
        var handler = new SetPractitionerPaymentPolicyHandler(policies, Clock);
        await handler.HandleAsync(new SetPractitionerPaymentPolicyCommand(Teacher, PaymentTimingPolicy.Required, false), CancellationToken.None);

        var view = await new GetPractitionerPaymentPolicyQueryHandler(policies)
            .HandleAsync(new GetPractitionerPaymentPolicyQuery(other), CancellationToken.None);

        Assert.Null(view.TimingPolicy);
        Assert.Null(view.CashAccepted);
    }
}
