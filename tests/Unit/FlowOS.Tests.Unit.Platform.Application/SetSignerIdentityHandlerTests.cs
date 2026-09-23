// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #6036 — a thin orchestration layer over Subscription.SetSignerIdentity; the domain guard tests
// (SubscriptionTests.cs) cover the actual rules, this covers "found → sets → saves once" and the
// not-found caller-bug guard, mirroring RequestSubscriptionCancellationHandlerTests.
public sealed class SetSignerIdentityHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 23, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Trial = TimeSpan.FromDays(14);

    private static SubscriptionSubject Studio() => SubscriptionSubject.Studio(TenantId.New());

    [Fact]
    public async Task HandleAsync_SetsTheSignerIdentity_AndSavesOnce()
    {
        var subject = Studio();
        var sub = Subscription.StartTrial(subject, SubscriptionPlan.Starter, BillingPeriod.Month, Now, Trial);
        var repo = new FakeSubscriptionRepository(sub);
        var handler = new SetSignerIdentityHandler(repo);
        var identity = new SigningIdentity("Наталя Коваль", SignerRole.AccountHolder, null);

        await handler.HandleAsync(new SetSignerIdentityCommand(subject, identity), Now, CancellationToken.None);

        Assert.Equal(identity, sub.SignerIdentity);
        Assert.Equal(1, repo.SaveCount);
    }

    [Fact]
    public async Task HandleAsync_ForASubjectWithNoSubscription_Throws()
    {
        var repo = new FakeSubscriptionRepository();
        var handler = new SetSignerIdentityHandler(repo);
        var identity = new SigningIdentity("Name", SignerRole.AccountHolder, null);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new SetSignerIdentityCommand(Studio(), identity), Now, CancellationToken.None));
        Assert.Equal("platform.subscription.not_found", ex.Message);
        Assert.Equal(0, repo.SaveCount);
    }

    [Fact]
    public async Task HandleAsync_PropagatesTheDomainGuard_ForABlankName()
    {
        var subject = Studio();
        var sub = Subscription.StartTrial(subject, SubscriptionPlan.Starter, BillingPeriod.Month, Now, Trial);
        var repo = new FakeSubscriptionRepository(sub);
        var handler = new SetSignerIdentityHandler(repo);
        var identity = new SigningIdentity("   ", SignerRole.AccountHolder, null);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new SetSignerIdentityCommand(subject, identity), Now, CancellationToken.None));
        Assert.Equal("platform.subscription.signer_name_required", ex.Message);
        Assert.Equal(0, repo.SaveCount);
    }
}
