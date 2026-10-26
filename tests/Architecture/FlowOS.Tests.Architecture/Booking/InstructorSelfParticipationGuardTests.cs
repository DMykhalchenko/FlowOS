using System.Reflection;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Tests.Architecture.Platform;

namespace FlowOS.Tests.Architecture.Booking;

/// <summary>
/// #6379 — the structural guard the issue asked for over a fourth hand-written copy of the same check:
/// "an architecture/guard test... that fails the build if a new 'grants the actor a place in a slot'
/// factory ships with no instructor-ownership check wired to it." <c>WaitlistEntry.Join</c> took no
/// instructor fact at all while <c>Booking.Create</c> refused it three lines away in the same module — a
/// parity gap invisible to every domain unit test, because a unit test only proves the guard it was
/// written to prove, never the guard a sibling method forgot to have.
///
/// <para><b>The surface, not a list of names.</b> Every public static factory on a type in
/// <c>FlowOS.Modules.Booking.Domain.Entities</c> that returns its own declaring type (the "grants a
/// participation" shape — a constructor-by-another-name) and takes a <see cref="SlotId"/> — i.e. hands
/// the caller a NEW seat or queue-place tied to a slot. A future such factory that omits the call into
/// <see cref="SlotParticipationGuard"/> fails this test on the commit that adds it, before any reviewer
/// has to notice the omission by eye.</para>
/// </summary>
public sealed class InstructorSelfParticipationGuardTests
{
    [Fact]
    public void EverySlotParticipationFactory_CallsTheSharedInstructorGuard()
    {
        var candidates = SlotParticipationFactories().ToList();

        // If the shape below ever stops matching the known factories (a rename, a signature change),
        // the offender search further down would pass VACUOUSLY — zero candidates, zero offenders —
        // exactly the failure mode this guard exists to prevent, one level up. Pin the known membership
        // so a shape drift fails loudly instead of silently stopping to check anything.
        var expectedKnown = new HashSet<string>
        {
            "FlowOS.Modules.Booking.Domain.Entities.Booking.Create",
            "FlowOS.Modules.Booking.Domain.Entities.Booking.CreateForVenuelessEvent",
            "FlowOS.Modules.Booking.Domain.Entities.Booking.CreateForActorOnTenantSlot",
            "FlowOS.Modules.Booking.Domain.Entities.WaitlistEntry.Join",
        };
        var found = candidates.Select(m => $"{m.DeclaringType!.FullName}.{m.Name}").ToHashSet();

        Assert.True(
            expectedKnown.IsSubsetOf(found),
            "This guard's candidate shape (public static factory, returns its own declaring type, takes a "
            + "SlotId) no longer matches the known slot-participation factories — update the shape rather "
            + "than leaving this guard vacuous. Missing: " + string.Join(", ", expectedKnown.Except(found)));

        var offenders = candidates
            .Where(m => !IlCallScanner.ResolveCallSites(m).Any(callee =>
                callee.DeclaringType == typeof(SlotParticipationGuard)
                && callee.Name == nameof(SlotParticipationGuard.EnsureBookerIsNotSlotInstructor)))
            .Select(m => $"{m.DeclaringType!.Name}.{m.Name}")
            .ToList();

        Assert.True(
            offenders.Count == 0,
            $"Every factory that grants a slot participation must call {nameof(SlotParticipationGuard)}."
            + $"{nameof(SlotParticipationGuard.EnsureBookerIsNotSlotInstructor)} — a class's own instructor "
            + "must never be handed a seat or a queue place in it (#6379). Offenders: " + string.Join(", ", offenders));
    }

    private static IEnumerable<MethodInfo> SlotParticipationFactories() =>
        typeof(SlotParticipationGuard).Assembly.GetTypes()
            .Where(t => t.Namespace == typeof(SlotParticipationGuard).Namespace)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Where(m => m.ReturnType == m.DeclaringType)
            .Where(m => m.GetParameters().Any(p => p.ParameterType == typeof(SlotId)));
}
