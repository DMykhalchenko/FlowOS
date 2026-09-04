using FlowOS.Modules.Payments.Domain.Aggregates;

namespace FlowOS.Tests.Architecture.Payments;

/// <summary>
/// #5097 — the vacuous-pass control the settlement/abandonment guards' remarks named as their open risk:
/// "if a transition is wrongly excluded AND its handler is absent, both sets shrink together and the
/// assertion passes vacuously." Before this test, the only thing standing against that was four hard-coded
/// event names in each guard's own parse control — true of the transitions that exist today, silent about
/// one added tomorrow without a SettlesMoneyIn/EndsWithoutMoney attribute.
///
/// <para>This closes it directly rather than accepting it: every public void transition on
/// <see cref="Payment"/> and <see cref="Order"/> must now declare its role —
/// <see cref="SettlesMoneyInAttribute"/>, <see cref="EndsWithoutMoneyAttribute"/>, or
/// <see cref="ExemptFromMoneyTransitionCoverageAttribute"/> with a reason. A transition added without one
/// fails HERE, on the commit that adds it, independent of whether any subscriber for it exists — so the
/// "both sides shrink together" failure mode has no unclassified transition left to hide behind.</para>
/// </summary>
public sealed class MoneyTransitionCoverageTests
{
    [Fact]
    public void EveryPublicVoidTransition_OnPayment_IsClassified()
    {
        var unclassified = MoneyTransitionSurface.UnclassifiedTransitions(typeof(Payment));

        Assert.True(unclassified.Count == 0,
            "Payment." + string.Join(", Payment.", unclassified.Select(m => m.Name)) +
            " carries none of SettlesMoneyIn/EndsWithoutMoney/ExemptFromMoneyTransitionCoverage.");
    }

    [Fact]
    public void EveryPublicVoidTransition_OnOrder_IsClassified()
    {
        var unclassified = MoneyTransitionSurface.UnclassifiedTransitions(typeof(Order));

        Assert.True(unclassified.Count == 0,
            "Order." + string.Join(", Order.", unclassified.Select(m => m.Name)) +
            " carries none of SettlesMoneyIn/EndsWithoutMoney/ExemptFromMoneyTransitionCoverage.");
    }

    // The control's own control: a reflection call that silently found no methods at all would let both
    // assertions above pass vacuously too — the same failure mode this file exists to close, one level up.
    [Fact]
    public void TheReflectionPass_FindsPaymentAndOrdersKnownTransitions()
    {
        var paymentMethodNames = typeof(Payment)
            .GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.DeclaredOnly)
            .Where(m => m.ReturnType == typeof(void))
            .Select(m => m.Name)
            .ToHashSet();

        Assert.Contains("Accept", paymentMethodNames);
        Assert.Contains("MarkRefundConfirmed", paymentMethodNames);

        var orderMethodNames = typeof(Order)
            .GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.DeclaredOnly)
            .Where(m => m.ReturnType == typeof(void))
            .Select(m => m.Name)
            .ToHashSet();

        Assert.Contains("LapseWithoutAttempt", orderMethodNames);
        Assert.Contains("Void", orderMethodNames);
    }
}
