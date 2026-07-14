using System.Reflection;
using System.Runtime.CompilerServices;
using FlowOS.BuildingBlocks.Domain.Monetary;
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
    [Fact]
    public void AppendActEntry_HasOnlySanctionedParticipantInitiatedCallers()
    {
        var appendTypes = new[] { typeof(AppendActEntryHandler), typeof(AppendActEntryCommand) };
        var sanctioned = new HashSet<string> { "FlowOS.Web.Student.TrustReflectionClient" };

        var assemblies = new[]
        {
            typeof(AppendActEntryHandler).Assembly,                  // Practitioner.Application
            typeof(PractitionerInfrastructureExtensions).Assembly,  // Practitioner.Infrastructure
            typeof(TrustLedgerClient).Assembly,                     // Web
        };

        var callers = assemblies
            .SelectMany(SafeGetTypes)
            .Where(t => !appendTypes.Contains(t))
            // Skip compiler-generated types (async state machines / closures): the HandleAsync state
            // machine captures the command as a field — that is the handler itself, not a caller.
            .Where(t => !t.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false))
            .Where(t => appendTypes.Any(dep => DependsOn(t, dep)))
            .Select(t => t.FullName)
            .Where(name => name is not null && !sanctioned.Contains(name))
            .ToList();

        Assert.True(
            callers.Count == 0,
            "AppendActEntry must have no caller beyond the sanctioned participant-initiated list "
            + $"({string.Join(", ", sanctioned)}) — inv 3, system is not an actor. Found: " + string.Join(", ", callers));
    }

    private static bool ContainsMonetaryVerb(string name)
    {
        string[] verbs = ["Money", "Cash", "Redeem", "Withdraw", "Convert", "Exchange", "Payout", "Monetize", "Monetise"];
        return verbs.Any(v => name.Contains(v, StringComparison.OrdinalIgnoreCase));
    }

    private static bool DependsOn(Type type, Type dependency)
    {
        var ctorParam = type.GetConstructors()
            .SelectMany(c => c.GetParameters())
            .Any(p => p.ParameterType == dependency);

        var field = type
            .GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Any(f => f.FieldType == dependency);

        return ctorParam || field;
    }

    private static IEnumerable<Type> SafeGetTypes(Assembly assembly)
    {
        try { return assembly.GetTypes(); }
        catch { return []; }
    }
}
