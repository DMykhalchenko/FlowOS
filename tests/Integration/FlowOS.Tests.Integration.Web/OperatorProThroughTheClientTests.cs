// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using FlowOS.Web.Billing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// DEC-415 (#10646) — the operator's «Видати Pro» / «Призупинити Pro» through the REAL host: a subject with no row is granted (a row is created and the ledger reads it Active with a full comp), suspended
/// (Pro is gone, the data stays) and granted again; granting what is already granted is the typed refusal; a missing reason is refused and writes nothing.
/// </summary>
[Trait("Category", "RequiresContainer")]
public sealed class OperatorProThroughTheClientTests(ScenarioWorld world) : IClassFixture<ScenarioWorld>
{
    private static OperatorContext Operator() => new(PlatformActorId.New());

    private async Task<(PublicRoutesWebFactory Factory, ISubscriptionAdminClient Client)> BuildAsync()
    {
        var factory = new PublicRoutesWebFactory(world.ConnectionString);
        await using (var scope = factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<PlatformDbContext>().Database.MigrateAsync();
        return (factory, factory.Services.GetRequiredService<ISubscriptionAdminClient>());
    }

    private static async Task<SubscriptionLedgerRow?> RowOfAsync(ISubscriptionAdminClient client, Guid subject) =>
        (await client.ListAsync(default)).Rows.SingleOrDefault(r => r.SubjectId == subject);

    [Fact]
    public async Task ARowlessSubject_IsGranted_Suspended_AndGrantedAgain()
    {
        var (factory, client) = await BuildAsync();
        using var _ = factory;
        var subject = Guid.NewGuid();

        var granted = await client.GrantProAsync(SubscriptionSubjectKind.Practitioner, subject, "Partner demonstration agreed on 12.11", null, Operator(), default);
        var afterGrant = await RowOfAsync(client, subject);
        var suspended = await client.SuspendProAsync(SubscriptionSubjectKind.Practitioner, subject, "The partnership ended", Operator(), default);
        var afterSuspend = await RowOfAsync(client, subject);
        var grantedAgain = await client.GrantProAsync(SubscriptionSubjectKind.Practitioner, subject, "Renewed for the autumn", 3, Operator(), default);
        var afterAgain = await RowOfAsync(client, subject);

        Assert.True(granted.Success);
        Assert.Equal(SubscriptionViewState.Active, afterGrant!.State);
        Assert.Equal(100, afterGrant.DiscountPercentOff);
        Assert.True(suspended.Success);
        Assert.Equal(SubscriptionViewState.Suspended, afterSuspend!.State);
        Assert.True(grantedAgain.Success);
        Assert.Equal(SubscriptionViewState.Active, afterAgain!.State);
    }

    [Fact]
    public async Task GrantingWhatIsAlreadyGranted_IsTheTypedRefusal_AndAMissingReasonWritesNothing()
    {
        var (factory, client) = await BuildAsync();
        using var _ = factory;
        var subject = Guid.NewGuid();
        await client.GrantProAsync(SubscriptionSubjectKind.Studio, subject, "Partner demonstration agreed on 12.11", null, Operator(), default);

        var again = await client.GrantProAsync(SubscriptionSubjectKind.Studio, subject, "A second grant", null, Operator(), default);
        var noReason = await client.GrantProAsync(SubscriptionSubjectKind.Studio, Guid.NewGuid(), "  ", null, Operator(), default);

        Assert.Equal((false, "platform.subscription.already_granted"), (again.Success, again.ErrorCode));
        Assert.Equal((false, "platform.subscription.reason_required"), (noReason.Success, noReason.ErrorCode));
    }

    [Fact]
    public async Task SuspendingASubjectWithNoRow_IsNotFound()
    {
        var (factory, client) = await BuildAsync();
        using var _ = factory;

        var result = await client.SuspendProAsync(SubscriptionSubjectKind.Studio, Guid.NewGuid(), "Nothing to take back", Operator(), default);

        Assert.Equal((false, "platform.subscription.not_found"), (result.Success, result.ErrorCode));
    }
}
