using System.Reflection;
using FlowOS.Modules.Payments.Domain.Aggregates;

namespace FlowOS.Tests.Architecture.Payments;

/// <summary>
/// #5097 — the shared read side of SettlesMoneyInAttribute / EndsWithoutMoneyAttribute. Every guard that
/// used to derive a money-transition surface by regex over Payment.cs/Order.cs text (and broke twice over
/// on a rewording, #5084) now reads the compiled attribute off the aggregate's methods instead — immune to
/// comment placement, guard-clause wording, or member ordering, because it never looks at source text.
/// </summary>
internal static class MoneyTransitionSurface
{
    public static HashSet<string> SettlementEvents(Type aggregateType)
        => EventsFor<SettlesMoneyInAttribute>(aggregateType, a => a.EventType);

    public static HashSet<string> AbandonmentEvents(Type aggregateType)
        => EventsFor<EndsWithoutMoneyAttribute>(aggregateType, a => a.EventType);

    /// <summary>
    /// Every public instance void method declared directly on <paramref name="aggregateType"/> that
    /// carries none of SettlesMoneyIn / EndsWithoutMoney / ExemptFromMoneyTransitionCoverage — the
    /// completeness check's raw material. A non-empty result means a transition was added without
    /// classifying it either way.
    /// </summary>
    public static IReadOnlyList<MethodInfo> UnclassifiedTransitions(Type aggregateType)
        => TransitionMethods(aggregateType)
            .Where(m => m.GetCustomAttribute<SettlesMoneyInAttribute>() is null
                && m.GetCustomAttribute<EndsWithoutMoneyAttribute>() is null
                && m.GetCustomAttribute<ExemptFromMoneyTransitionCoverageAttribute>() is null)
            .ToList();

    private static HashSet<string> EventsFor<TAttribute>(Type aggregateType, Func<TAttribute, Type> eventType)
        where TAttribute : Attribute
    {
        var events = new HashSet<string>();

        foreach (var method in TransitionMethods(aggregateType))
        {
            var attribute = method.GetCustomAttribute<TAttribute>();
            if (attribute is not null)
                events.Add(eventType(attribute).FullName!);
        }

        return events;
    }

    // Public, instance, declared directly on the aggregate and returning void — the same shape every
    // transition guard already assumed of "one public void method per outcome", now asked of the type's
    // metadata rather than of a regex split on "public void ".
    private static IEnumerable<MethodInfo> TransitionMethods(Type aggregateType)
        => aggregateType.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.ReturnType == typeof(void));
}
