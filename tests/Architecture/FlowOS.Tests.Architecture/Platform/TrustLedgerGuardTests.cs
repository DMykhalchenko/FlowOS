using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using FlowOS.BuildingBlocks.Domain.Monetary;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using FlowOS.Modules.Practitioner.Infrastructure;
using FlowOS.Web.Practitioner;

namespace FlowOS.Tests.Architecture.Platform;

/// <summary>
/// Structural guards for the blueprint §6 trust-ledger invariants that cannot be expressed as a
/// domain unit test (TRC-TRUST-LEDGER-001). The §6-row → test mapping is recorded in
/// docs/domain/invariants.md (INV-TRUST-*).
/// </summary>
public sealed class TrustLedgerGuardTests
{
    // Inv 4 / DEC-019 — non-convertibility: the ledger exposes no path that turns trust into money.
    [Fact]
    public void TrustLedger_HasNoBalanceToMoneyConversion()
    {
        var offenders = new[] { typeof(TrustLedger), typeof(TrustLedgerEntry) }
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(m => m.ReturnType == typeof(Money)
                     || m.GetParameters().Any(p => p.ParameterType == typeof(Money))
                     || ContainsMonetaryVerb(m.Name))
            .Select(m => $"{m.DeclaringType!.Name}.{m.Name}")
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "TrustLedger must never convert balance to money (inv 4 / DEC-019). Offenders: " + string.Join(", ", offenders));
    }

    // Inv 9 / DEC-027 §6 forward-only weighting — blueprint row 189 states "no re-price path" as a
    // structural guarantee, but until now only the PRESENCE of a pinned WeightVersion was tested
    // (AppendActEntry_PinsNonEmptyWeightVersionOnEveryEntry); nothing asserted the ABSENCE of a method
    // that could re-apply a config version to an already-appended entry. #4055.
    [Fact]
    public void TrustLedger_HasNoRepricePath()
    {
        var appendMethod = typeof(TrustLedger).GetMethod(
            nameof(TrustLedger.AppendActEntry), BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);

        // AppendActEntry is the one sanctioned method that takes a WeightConfigVersion — it must exist,
        // or the exclusion below silently widens into "no method may take a WeightConfigVersion at all"
        // and this guard would pass vacuously the day AppendActEntry itself is renamed away.
        Assert.True(appendMethod is not null,
            $"{nameof(TrustLedger)}.{nameof(TrustLedger.AppendActEntry)} no longer exists — update this guard "
            + "rather than leaving it vacuous.");

        var offenders = new[] { typeof(TrustLedger), typeof(TrustLedgerEntry) }
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(m => m != appendMethod)
            // TrustLedgerEntry's positional-record properties compile to init-only setters, which are
            // WHY the entry is immutable (TrustLedgerEntry_IsImmutableSealedRecord) — not a mutation
            // path. A regular (non-init) settable WeightVersion property WOULD be a real re-price path
            // and must still be caught, so only the init-only shape is excluded here.
            .Where(m => !IsInitOnlySetter(m))
            .Where(m => m.GetParameters().Any(p => p.ParameterType == typeof(WeightConfigVersion))
                     || ContainsRepriceVerb(m.Name))
            .Select(m => $"{m.DeclaringType!.Name}.{m.Name}")
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "TrustLedger must expose no re-price path — a pinned WeightVersion is worthless as a "
            + "forward-only guarantee (DEC-027 / inv 9) if some other method can re-apply a config "
            + "version to an existing entry. Offenders: " + string.Join(", ", offenders));
    }

    // Inv 7 / §7 — the entry is platform-scoped; no person/tenant-joinable key is persisted on it.
    [Fact]
    public void TrustLedgerEntry_HasNoTenantId()
    {
        var offenders = typeof(TrustLedgerEntry).GetProperties()
            .Where(p => p.PropertyType == typeof(TenantId)
                     || p.Name.Contains("Tenant", StringComparison.OrdinalIgnoreCase))
            .Select(p => p.Name)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "TrustLedgerEntry must carry no TenantId (inv 7 / §7). Offenders: " + string.Join(", ", offenders));
    }

    // Inv 1 (no decay) + inv 6 (append-only): AppendActEntry is the only business mutator —
    // no remove / update / decay / set-balance path exists. ClearDomainEvents only drains the
    // event buffer after persistence and does not mutate ledger state.
    [Fact]
    public void TrustLedger_AppendActEntry_IsTheOnlyStateMutator()
    {
        var allowed = new HashSet<string> { "AppendActEntry", "ClearDomainEvents" };

        var mutators = typeof(TrustLedger)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName)
            .Select(m => m.Name)
            .Where(name => !allowed.Contains(name))
            .ToList();

        Assert.True(
            mutators.Count == 0,
            "TrustLedger must expose only AppendActEntry as a state mutator — no decay/remove/update path "
            + "(inv 1 / inv 6 / RES-007). Found: " + string.Join(", ", mutators));
    }

    // Inv 3 — the system is not an actor: every AppendActEntry caller must be triggered by a
    // participant's own action, never a background/scheduled/system one. TrustReflectionClient is the
    // sanctioned exception (#2723) — the interim direct-call wiring (AGENTS.md #1904) from a student's
    // own Save on the reflection page into the recipient's ledger, standing in for the event dispatcher
    // that doesn't exist yet (#2544). Any OTHER caller — in particular anything that isn't reachable
    // from a human clicking something — would violate inv 3 and must not be added here silently.
    //
    // This guard enumerates .NET callers, which is an APPROXIMATION of inv 3: the invariant binds the
    // request principal (DEC-080), and a caller is only a proxy for one. That is why seed fixtures trip
    // it on the letter while being out of its scope, and why they are kept in a separate set below.
    [Fact]
    public void AppendActEntry_HasOnlySanctionedParticipantInitiatedCallers()
    {
        var appendTypes = new[] { typeof(AppendActEntryHandler), typeof(AppendActEntryCommand) };

        // Callers that carry a request principal. Inv 3 is about that principal, so this is the set the
        // invariant actually constrains — adding to it is a product decision every time.
        var sanctionedProduction = new HashSet<string>
        {
            "FlowOS.Web.Student.TrustReflectionClient",
            // #4370 (DEC-020, reconciled #4369) — GrantPorukaHandler appends the endorsing studio's own
            // ledger entry synchronously inside the same Application-layer handler a studio's
            // GrantPorukaCommand invokes; it is reachable only from that command, never from a
            // background/outbox path (an outbox consumer was rejected for exactly this invariant — see
            // the handler's own comment).
            "FlowOS.Modules.Practitioner.Application.Commands.GrantPorukaHandler",
            // #4378 — cross-module composer for TrustEdgeEligibilityRaised (Attendance) →
            // AppendActEntry. Cannot be a same-module direct call like GrantPorukaHandler's (Attendance
            // and Practitioner are separate modules), so it lives in the Web composition root instead —
            // reachable only from the two participant-initiated Web callers that invoke it
            // (AttendanceAdminClient.SealOccurrenceForSlotAsync — the host's own seal click —
            // and TrustReflectionClient.ConfirmPresenceAsync — a participant's own self-attest).
            // Never called from the background OccurrenceTimeoutService seal path.
            "FlowOS.Web.Practitioner.TrustEligibilityLedgerComposer",
        };

        // Seed fixtures. DEC-080 ruled these OUT OF SCOPE for inv 3 rather than exempt from it: a seeder
        // runs at startup with no principal to reject and serves nobody, and both the signaller and the
        // beneficiary are fabricated platform actors, so no earned reputation moves. They stay on
        // AppendActEntryHandler deliberately — a direct-EF seeding path would bypass inv 2 / DEC-022 /
        // DEC-027 and make "AppendActEntry is the only write path" false while its test stayed green.
        // The containment is SeedRunner's seed.forbidden_in_production throw, not this list.
        var sanctionedSeedFixtures = new HashSet<string>
        {
            "FlowOS.Web.Seeding.DemoStudentReturningScenario",
            "FlowOS.Web.Seeding.DemoTeacherRegularCycleScenario",
        };

        // Two flat names in one set would let a future production caller inherit the seeders'
        // justification silently. Being a seed fixture is checked here, not asserted in the comment
        // above: a name that stops living under the seeding namespace stops being covered by DEC-080.
        var misfiled = sanctionedSeedFixtures
            .Where(name => !name.StartsWith("FlowOS.Web.Seeding.", StringComparison.Ordinal))
            .ToList();

        Assert.True(
            misfiled.Count == 0,
            "The seed-fixture allowlist is scoped to FlowOS.Web.Seeding by DEC-080 — a caller outside it "
            + "carries a request principal and belongs in sanctionedProduction. Misfiled: " + string.Join(", ", misfiled));

        var sanctioned = new HashSet<string>(sanctionedProduction.Concat(sanctionedSeedFixtures));

        var assemblies = new[]
        {
            typeof(AppendActEntryHandler).Assembly,                  // Practitioner.Application
            typeof(PractitionerInfrastructureExtensions).Assembly,  // Practitioner.Infrastructure
            typeof(TrustLedgerClient).Assembly,                     // Web
        };

        var callers = assemblies
            .SelectMany(SafeGetTypes)
            .Select(t => (Type: t, Outer: OuterCaller(t)))
            // The handler/command's own async state machine captures the command as a field — that is
            // the handler dispatching itself, not an external caller. Every real caller resolves the
            // handler from DI per-operation inside an async method (ADR-0014 scope isolation forbids
            // constructor injection), so that state machine — not the outer method — is where the IL
            // actually references AppendActEntryHandler/Command; walking up to the nearest
            // non-compiler-generated declaring type is what makes it visible here at all.
            .Where(x => x.Outer is not null && !appendTypes.Contains(x.Outer))
            .Where(x => appendTypes.Any(dep => DependsOn(x.Type, dep)))
            .Select(x => x.Outer!.FullName)
            .Where(name => name is not null)
            .Distinct()
            .Where(name => !sanctioned.Contains(name!))
            .ToList();

        Assert.True(
            callers.Count == 0,
            "AppendActEntry must have no caller beyond the sanctioned participant-initiated list "
            + $"({string.Join(", ", sanctioned)}) — inv 3, system is not an actor. Found: " + string.Join(", ", callers));
    }

    // #4385 — the sibling guard above only enumerates callers of AppendActEntryHandler/Command directly,
    // and TrustEligibilityLedgerComposer is already sanctioned there — so a NEW call site into the
    // composer (as opposed to a new call site into AppendActEntry itself) is invisible to it entirely.
    // That is the "approximation" its own comment names, made concrete: this issue is the first PR to add
    // a second Web-layer caller of the composer since #4378 introduced it, and nothing above would have
    // caught a background caller reaching it through some future path. This guard closes that specific
    // gap by enumerating the composer's OWN callers instead, one level up the chain.
    [Fact]
    public void TrustEligibilityLedgerComposer_HasOnlySanctionedCallers()
    {
        var composerType = typeof(TrustLedgerClient).Assembly.GetType("FlowOS.Web.Practitioner.TrustEligibilityLedgerComposer")
            ?? throw new InvalidOperationException(
                "FlowOS.Web.Practitioner.TrustEligibilityLedgerComposer no longer exists at that name — "
                + "update this guard rather than leaving it vacuous.");

        // Type-level, matching the sibling guard's own granularity: a sanctioned type may hold more than
        // one call site into the composer (AttendanceAdminClient does, after #4385 — SealOccurrenceForSlotAsync
        // and the sealed-roster-reopen settlement in GetRosterForSlotAsync), and every one of them must
        // still be a live, participant-initiated Web request, never a background/scheduled one.
        var sanctioned = new HashSet<string>
        {
            // #4378 — SealOccurrenceForSlotAsync (the host's own seal click).
            // #4385 — GetRosterForSlotAsync's settlement of a sealed occurrence's pending ledger edges,
            // triggered by the host's own authenticated roster reopen — never OccurrenceTimeoutService.
            "FlowOS.Web.Attendance.AttendanceAdminClient",
            // #4378 — ConfirmPresenceAsync (a participant's own self-attest).
            "FlowOS.Web.Student.TrustReflectionClient",
        };

        var callers = new[] { typeof(TrustLedgerClient).Assembly }
            .SelectMany(SafeGetTypes)
            .Select(t => (Type: t, Outer: OuterCaller(t)))
            .Where(x => x.Outer is not null && x.Outer != composerType)
            .Where(x => DependsOn(x.Type, composerType))
            .Select(x => x.Outer!.FullName)
            .Where(name => name is not null)
            .Distinct()
            .Where(name => !sanctioned.Contains(name!))
            .ToList();

        Assert.True(
            callers.Count == 0,
            "TrustEligibilityLedgerComposer must have no caller beyond the sanctioned participant-initiated "
            + $"list ({string.Join(", ", sanctioned)}) — inv 3, system is not an actor. Found: " + string.Join(", ", callers));
    }

    // Regression for #4027: DependsOn previously matched only a constructor parameter or a field, so it
    // detected zero real callers — every one resolves the handler from DI per-operation inside an async
    // method instead (ADR-0014 forbids ctor injection). Proves the mechanism can answer "no" as well as
    // "yes" (AGENTS.md → Evidence): the DI-resolving and inline-constructing shapes below must be found,
    // and the unrelated shape must not be — the exact three-way split #4027 measured on the real code
    // (2 real hits, 0 before the fix, 1 false-positive DI-registration hit caught and excluded).
    [Fact]
    public void DependsOn_DetectsDiResolutionAndInlineConstruction_ButNotUnrelatedCode()
    {
        Assert.True(CallerDetected(typeof(DiResolvingCaller), typeof(AppendActEntryHandler)),
            $"{nameof(DiResolvingCaller)} calls GetRequiredService<AppendActEntryHandler>() and must be detected.");
        Assert.True(CallerDetected(typeof(InlineConstructingCaller), typeof(AppendActEntryCommand)),
            $"{nameof(InlineConstructingCaller)} constructs AppendActEntryCommand inline and must be detected.");
        Assert.False(CallerDetected(typeof(RegistrationOnlyCaller), typeof(AppendActEntryHandler)),
            $"{nameof(RegistrationOnlyCaller)} only registers the handler with DI (AddScoped<T>) and must NOT be flagged as a caller.");
        Assert.False(CallerDetected(typeof(UnrelatedCaller), typeof(AppendActEntryHandler)),
            $"{nameof(UnrelatedCaller)} has no reference to the handler at all and must NOT be flagged.");
    }

    // Mirrors how the real guard finds a caller: DependsOn is evaluated per-type, including nested
    // compiler-generated types (async state machines) — the outer method's own IL rarely references the
    // dependency directly, since the body that does is compiler-lowered into a nested type.
    private static bool CallerDetected(Type container, Type dependency) =>
        new[] { container }
            .Concat(container.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
            .Any(t => DependsOn(t, dependency));

    private sealed class DiResolvingCaller
    {
        public static async Task RunAsync(IServiceProvider sp)
        {
            var handler = sp.GetRequiredService<AppendActEntryHandler>();
            await Task.Yield();
            _ = handler;
        }
    }

    private sealed class InlineConstructingCaller
    {
        public static AppendActEntryCommand Build(Guid actorId) =>
            new(
                new PlatformActorId(actorId),
                TrustActType.AttendanceConfirmed,
                TrustSubjectRef.From(new PlatformActorId(actorId)),
                [TrustSubjectRef.From(new PlatformActorId(actorId))],
                new WeightConfigVersion("1"));
    }

    private sealed class RegistrationOnlyCaller
    {
        public static void Register(IServiceCollection services) =>
            services.AddScoped<AppendActEntryHandler>();
    }

    private sealed class UnrelatedCaller
    {
        public static int AddOne(int x) => x + 1;
    }

    // Compiler-generated types (async state machines, closures) have no identity of their own for
    // this guard — walk up to the nearest declaring type that isn't compiler-generated, which is the
    // type a human reading the source would call "the caller".
    private static Type? OuterCaller(Type t)
    {
        var current = t;
        while (current is not null && current.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false))
        {
            current = current.DeclaringType;
        }

        return current;
    }

    private static bool ContainsMonetaryVerb(string name)
    {
        string[] verbs = ["Money", "Cash", "Redeem", "Withdraw", "Convert", "Exchange", "Payout", "Monetize", "Monetise"];
        return verbs.Any(v => name.Contains(v, StringComparison.OrdinalIgnoreCase));
    }

    private static bool ContainsRepriceVerb(string name)
    {
        string[] verbs = ["Reprice", "Repricing", "Reweigh", "Rebase", "Recalculate", "Recompute", "UpdateWeight", "SetWeight", "ChangeWeight"];
        return verbs.Any(v => name.Contains(v, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsInitOnlySetter(MethodInfo method) =>
        method.IsSpecialName
        && method.Name.StartsWith("set_", StringComparison.Ordinal)
        && method.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit));

    private static bool DependsOn(Type type, Type dependency)
    {
        var ctorParam = type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .SelectMany(c => c.GetParameters())
            .Any(p => p.ParameterType == dependency);

        var field = type
            .GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            .Any(f => f.FieldType == dependency);

        if (ctorParam || field)
        {
            return true;
        }

        // Every real caller resolves the handler from DI per-operation instead of constructor-injecting
        // it (ADR-0014 scope isolation), and builds the command as a local or an inline `new` argument —
        // neither shows up as a ctor parameter or a field. Read the IL instead of the shape: a caller
        // either declares a local of the dependency's type, constructs it directly (`newobj`), or resolves
        // it as a generic type argument (`GetRequiredService<AppendActEntryHandler>()`).
        var members = type
            .GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Cast<MethodBase>()
            .Concat(type.GetConstructors(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly));

        return members.Any(m => MethodReferencesType(m, dependency));
    }

    private static bool MethodReferencesType(MethodBase method, Type dependency)
    {
        var body = method.GetMethodBody();
        if (body is null)
        {
            return false;
        }

        if (body.LocalVariables.Any(l => l.LocalType == dependency))
        {
            return true;
        }

        return IlCallScanner.ResolveCallSites(method).Any(callee =>
            // newobj FlowOS...AppendActEntryCommand::.ctor(...) — direct construction without a local
            // (e.g. passed inline as a call argument).
            callee.DeclaringType == dependency
            // call ...GetRequiredService<AppendActEntryHandler>(IServiceProvider) — a generic method
            // instantiated with the dependency type. This is the shape every real caller uses. Scoped to
            // resolution calls specifically — DI *registration* (`services.AddScoped<AppendActEntryHandler>()`
            // in the module's composition root) is the same IL shape (a generic method call instantiated
            // with the dependency type) but declares the handler exists, it doesn't invoke it.
            || (callee.IsGenericMethod
                && callee.Name is nameof(ServiceProviderServiceExtensions.GetRequiredService) or nameof(ServiceProviderServiceExtensions.GetService)
                && callee.GetGenericArguments().Contains(dependency)));
    }

    private static IEnumerable<Type> SafeGetTypes(Assembly assembly)
    {
        try { return assembly.GetTypes(); }
        catch { return []; }
    }
}
