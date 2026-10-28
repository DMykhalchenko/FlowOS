// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Seeding;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #8908 — a seed step that depends on an outbox handler's result waits for the result itself, and says what never arrived when it does not.
public sealed class WaitForProjectionTests
{
    private static readonly IServiceProvider Services = new ServiceCollection().BuildServiceProvider();

    [Fact]
    public async Task ItWaitsPastRoundsInWhichTheResultHasNotArrived_ThenReturns()
    {
        var asked = 0;

        await DemoPeople.WaitForProjectionAsync(Services, _ => Task.FromResult(++asked >= 4), "never", CancellationToken.None, TimeSpan.FromSeconds(10));

        Assert.Equal(4, asked);
    }

    [Fact]
    public async Task ItFailsLoudNamingWhatNeverArrived_WhenTheDeadlinePasses()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DemoPeople.WaitForProjectionAsync(Services, _ => Task.FromResult(false), "the late cancellation did not arrive", CancellationToken.None, TimeSpan.FromMilliseconds(300)));

        Assert.Equal("the late cancellation did not arrive", ex.Message);
    }
    [Fact]
    public async Task TheFailureCarriesWhatTheStepCouldSeeWhenItGaveUp()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DemoPeople.WaitForProjectionAsync(
                Services, _ => Task.FromResult(false), "nothing arrived", CancellationToken.None, TimeSpan.FromMilliseconds(300),
                describeState: _ => Task.FromResult("charges [Due, Settled, Due]")));

        Assert.Equal("nothing arrived | charges [Due, Settled, Due]", ex.Message);
    }

    [Fact]
    public async Task ADescriptionThatItselfFails_DoesNotHideTheFailure()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DemoPeople.WaitForProjectionAsync(
                Services, _ => Task.FromResult(false), "nothing arrived", CancellationToken.None, TimeSpan.FromMilliseconds(300),
                describeState: _ => throw new TimeoutException()));

        Assert.StartsWith("nothing arrived", ex.Message);
        Assert.Contains("state unreadable", ex.Message);
    }
}
