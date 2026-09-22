using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Platform;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// #5879 second slice — the aggregation rules docs/ui/pages/platform/users/spec.md → *The emptiness
/// indicator* states in words: the control gates everything, any Unknown probe makes the whole account
/// Unknown, and only every probe answering Zero asserts «Порожній».
/// </summary>
public sealed class EmptinessCalculatorTests
{
    private static readonly Guid Operator = Guid.NewGuid();
    private static readonly Guid Subject = Guid.NewGuid();

    private static IEmptinessCalculator BuildCalculator(params IEmptinessProbe[] probes)
    {
        var services = new ServiceCollection();
        foreach (var probe in probes)
            services.AddSingleton<IEmptinessProbe>(probe);
        return new EmptinessCalculator(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }

    [Fact]
    public async Task Empty_WhenControlPasses_AndEveryProbeAnswersZero()
    {
        // The identity probe itself is real data too — it must answer NonZero for the OPERATOR (the
        // control) but Zero for the SUBJECT here, or the subject would legitimately read HasData from
        // it, same as any other probe.
        var calculator = BuildCalculator(
            new PerActorProbe("identity", isIdentity: true, id => id == Operator ? ProbeAnswer.NonZero : ProbeAnswer.Zero),
            new FakeProbe("other", isIdentity: false, ProbeAnswer.Zero));

        var result = await calculator.ComputeAsync(Subject, Operator, CancellationToken.None);

        Assert.Equal(EmptinessState.Empty, result);
    }

    [Fact]
    public async Task HasData_WhenAnyProbeAnswersNonZero()
    {
        var calculator = BuildCalculator(
            new FakeProbe("identity", isIdentity: true, ProbeAnswer.NonZero),
            new FakeProbe("other", isIdentity: false, ProbeAnswer.NonZero));

        var result = await calculator.ComputeAsync(Subject, Operator, CancellationToken.None);

        Assert.Equal(EmptinessState.HasData, result);
    }

    [Fact]
    public async Task Unknown_WhenAnyProbeCannotAnswer_EvenIfOthersAreZero()
    {
        var calculator = BuildCalculator(
            new FakeProbe("identity", isIdentity: true, ProbeAnswer.NonZero),
            new FakeProbe("uncertain", isIdentity: false, ProbeAnswer.Unknown),
            new FakeProbe("zero", isIdentity: false, ProbeAnswer.Zero));

        var result = await calculator.ComputeAsync(Subject, Operator, CancellationToken.None);

        Assert.Equal(EmptinessState.Unknown, result);
    }

    [Fact]
    public async Task Unknown_WhenAProbeThrows_RatherThanCrashingOrReadingAsZero()
    {
        var calculator = BuildCalculator(
            new FakeProbe("identity", isIdentity: true, ProbeAnswer.NonZero),
            new ThrowingProbe());

        var result = await calculator.ComputeAsync(Subject, Operator, CancellationToken.None);

        Assert.Equal(EmptinessState.Unknown, result);
    }

    [Fact]
    public async Task Unknown_ForEveryAccount_WhenTheControlsIdentityProbeIsNotNonZero()
    {
        // The identity probe answers Zero for the OPERATOR here — a wrong scope, per the spec's control
        // rule — so nothing may read «Порожній», even an account whose own probes are all zero.
        var calculator = BuildCalculator(
            new FakeProbe("identity", isIdentity: true, ProbeAnswer.Zero),
            new FakeProbe("other", isIdentity: false, ProbeAnswer.Zero));

        var result = await calculator.ComputeAsync(Subject, Operator, CancellationToken.None);

        Assert.Equal(EmptinessState.Unknown, result);
    }

    [Fact]
    public async Task Unknown_WhenNoProbeIsRegisteredAtAll()
    {
        var calculator = BuildCalculator();

        var result = await calculator.ComputeAsync(Subject, Operator, CancellationToken.None);

        Assert.Equal(EmptinessState.Unknown, result);
    }

    [Fact]
    public async Task ComputeManyAsync_RunsTheControlOnce_NotOncePerAccount()
    {
        var accounts = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        var identity = new CountingProbe("identity", isIdentity: true,
            id => id == Operator ? ProbeAnswer.NonZero : ProbeAnswer.Zero);
        var other = new FakeProbe("other", isIdentity: false, ProbeAnswer.Zero);
        var calculator = BuildCalculator(identity, other);

        var results = await calculator.ComputeManyAsync(accounts, Operator, CancellationToken.None);

        Assert.All(accounts, id => Assert.Equal(EmptinessState.Empty, results[id]));
        // One control run + one run per distinct account.
        Assert.Equal(accounts.Length + 1, identity.CallCount);
    }

    private sealed class FakeProbe(string sourceName, bool isIdentity, ProbeAnswer answer) : IEmptinessProbe
    {
        public string SourceName => sourceName;
        public bool IsIdentitySignal => isIdentity;

        public Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(answer);
    }

    private sealed class PerActorProbe(string sourceName, bool isIdentity, Func<Guid, ProbeAnswer> answer) : IEmptinessProbe
    {
        public string SourceName => sourceName;
        public bool IsIdentitySignal => isIdentity;

        public Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(answer(actorId.Value));
    }

    private sealed class CountingProbe(string sourceName, bool isIdentity, Func<Guid, ProbeAnswer> answer) : IEmptinessProbe
    {
        public int CallCount { get; private set; }
        public string SourceName => sourceName;
        public bool IsIdentitySignal => isIdentity;

        public Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(answer(actorId.Value));
        }
    }

    private sealed class ThrowingProbe : IEmptinessProbe
    {
        public string SourceName => "throwing";

        public Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => throw new InvalidOperationException("simulated failure");
    }
}
