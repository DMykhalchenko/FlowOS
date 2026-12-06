// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Entitlements;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// D52-X66c (3), #12216 — the shop's gate no longer starts a trial while Release.Platform.ProLimits is on: a trial begins only with «Спробувати Pro» on «Тариф».
public sealed class ProEntitlementEndpointFilterTests
{
    private static readonly object Reached = new();

    [Fact]
    public async Task TheFlagOff_ANeverSubscribedStudio_GetsATrial_AndPasses()
    {
        var trials = new CountingTrials(grants: true);

        var result = await RunAsync(proLimitsOn: false, trials);

        Assert.Same(Reached, result);
        Assert.Equal(1, trials.Calls);
    }

    [Fact]
    public async Task TheFlagOff_ALapsedStudio_IsRefusedWithProRequired()
    {
        var trials = new CountingTrials(grants: false);

        var result = await RunAsync(proLimitsOn: false, trials);

        Assert.NotSame(Reached, result);
        Assert.Equal(1, trials.Calls);
    }

    [Fact]
    public async Task TheFlagOn_StartsNoTrial_AndTheRequestGoesThrough()
    {
        var trials = new CountingTrials(grants: true);

        var result = await RunAsync(proLimitsOn: true, trials);

        Assert.Same(Reached, result);
        Assert.Equal(0, trials.Calls);
    }

    private static async Task<object?> RunAsync(bool proLimitsOn, CountingTrials trials)
    {
        var services = new ServiceCollection()
            .AddSingleton<IReleaseFlagGate>(new Gate(proLimitsOn))
            .AddSingleton<IProEntitlementQuery>(new NotPro())
            .AddSingleton<IProTrialGrantService>(trials)
            .BuildServiceProvider();
        var http = new DefaultHttpContext
        {
            RequestServices = services,
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("tenant_id", Guid.NewGuid().ToString())], "test")),
        };

        return await new ProEntitlementEndpointFilter().InvokeAsync(
            new DefaultEndpointFilterInvocationContext(http), _ => ValueTask.FromResult<object?>(Reached));
    }

    private sealed class Gate(bool on) : IReleaseFlagGate
    {
        public bool IsEnabled(ReleaseFlag flag) => on && flag == ReleaseFlags.PlatformProLimits;
    }

    private sealed class NotPro : IProEntitlementQuery
    {
        public Task<bool> IsProAsync(TenantId tenant, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<bool> IsProAsync(PlatformActorId actor, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<bool> IsAtLeastAsync(TenantId tenant, ProTier minimumTier, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<bool> IsAtLeastAsync(PlatformActorId actor, ProTier minimumTier, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private sealed class CountingTrials(bool grants) : IProTrialGrantService
    {
        public int Calls { get; private set; }

        public Task<bool> EnsureTrialAsync(TenantId tenant, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(grants);
        }

        public Task<bool> EnsureTrialAsync(PlatformActorId actor, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(grants);
        }
    }
}
