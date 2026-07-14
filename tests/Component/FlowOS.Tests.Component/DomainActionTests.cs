using FlowOS.Web.Errors;

namespace FlowOS.Tests.Component;

// The circuit's net (#2708). The architecture guard checks that surfaces HAVE a net; these check that the
// net actually catches — and, just as importantly, that it lets a real bug through.
public sealed class DomainActionTests
{
    [Fact]
    public async Task Success_ReturnsNoRejection()
    {
        var rejection = await DomainAction.TryAsync(() => Task.CompletedTask);

        Assert.Null(rejection);
    }

    [Fact]
    public async Task DomainRejection_IsCaught_AndCarriesATranslatedSentence()
    {
        var rejection = await DomainAction.TryAsync(() =>
            throw new InvalidOperationException("tenant.invalid_telephone"));

        Assert.NotNull(rejection);
        Assert.Equal("tenant.invalid_telephone", rejection!.Code);
        Assert.True(rejection.IsKnown);
        Assert.False(string.IsNullOrWhiteSpace(rejection.Message));
    }

    // The rejection a surface never named — the one that used to kill the page. It is caught, and the
    // caller is told there is no sentence for it, so it can show its own generic line rather than put
    // «Error: some.code» in front of a person.
    [Fact]
    public async Task UnnamedDomainRejection_IsStillCaught_ButReportsItHasNoSentence()
    {
        var rejection = await DomainAction.TryAsync(() =>
            throw new InvalidOperationException("some.rule_added_next_month"));

        Assert.NotNull(rejection);
        Assert.False(rejection!.IsKnown);
        Assert.Equal(string.Empty, rejection.Message);
    }

    // THE ARM THAT MATTERS MOST. A NullReference is a BUG, not a refusal. If the net swallowed it, the
    // page would carry on as though the domain had politely declined — and the defect would be invisible,
    // which is exactly the disease this whole issue is about.
    [Fact]
    public async Task ARealBug_IsNotSwallowed()
    {
        await Assert.ThrowsAsync<NullReferenceException>(() =>
            DomainAction.TryAsync(() => throw new NullReferenceException()));
    }

    // An InvalidOperationException that is NOT a domain code (EF's «second operation on this context» —
    // #2453's own signature) is likewise a bug, and must keep bubbling.
    [Fact]
    public async Task AnInvalidOperationThatIsNotADomainCode_IsNotSwallowed()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DomainAction.TryAsync(() =>
                throw new InvalidOperationException("A second operation was started on this context instance")));
    }

    [Fact]
    public async Task ValueReturningTwin_ReturnsTheValue_OrTheRejection()
    {
        var (value, rejection) = await DomainAction.TryAsync(() => Task.FromResult(42));
        Assert.Equal(42, value);
        Assert.Null(rejection);

        var (refused, refusal) = await DomainAction.TryAsync<int>(() =>
            throw new InvalidOperationException("booking.class_is_full"));
        Assert.Equal(default, refused);
        Assert.NotNull(refusal);
        Assert.True(refusal!.IsKnown);
    }
}
