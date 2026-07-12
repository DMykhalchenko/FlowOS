using System.Reflection;
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Tests.Architecture.Platform;

// The outbox only works if NOTHING opts out of it (ADR-0015, #2549). These guards enumerate the code
// rather than trusting a list in a comment — a list is exactly how the previous state of affairs
// survived: 108 event types raised into a void that everyone believed was a dispatcher.
public sealed class DomainEventOutboxGuardTests
{
    // Load from DISK, not from AppDomain. An assembly the test never touched is not loaded, so
    // enumerating AppDomain returns a short and arbitrary list — and a guard that finds nothing
    // PASSES. That is the same shape of lie this whole epic is about, so both guards below also
    // assert that they found something to check.
    private static readonly Assembly[] FlowOsAssemblies = Directory
        .GetFiles(AppContext.BaseDirectory, "FlowOS.*.dll")
        .Select(TryLoad)
        .OfType<Assembly>()
        .ToArray();

    private static Assembly? TryLoad(string path)
    {
        try
        {
            return Assembly.LoadFrom(path);
        }
        catch (BadImageFormatException)
        {
            return null;
        }
    }

    private static IEnumerable<Type> TypesOf(Func<string, bool> assemblyName) =>
        FlowOsAssemblies
            .Where(a => assemblyName(a.GetName().Name ?? string.Empty))
            .SelectMany(a =>
            {
                try
                {
                    return a.GetTypes();
                }
                catch (ReflectionTypeLoadException ex)
                {
                    return ex.Types.OfType<Type>().ToArray();
                }
            });

    // An aggregate that raises events but does not declare the contract is invisible to the drain:
    // its events would be raised, ignored by persistence, and silently lost — the exact defect
    // ADR-0015 exists to end. The compiler cannot catch it, because the DomainEvents property is a
    // shape, not a type.
    [Fact]
    public void EveryAggregateThatRaisesEvents_DeclaresTheDomainEventsContract()
    {
        var carriers = TypesOf(n => n.StartsWith("FlowOS.Modules.", StringComparison.Ordinal))
            .Where(t => t is { IsClass: true, IsAbstract: false })
            .Where(t => t.GetProperty("DomainEvents", BindingFlags.Public | BindingFlags.Instance) is not null)
            .ToList();

        Assert.NotEmpty(carriers);

        var offenders = carriers
            .Where(t => !typeof(IHasDomainEvents).IsAssignableFrom(t))
            .Select(t => t.FullName)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "These aggregates raise domain events but do not implement IHasDomainEvents, so the outbox "
            + "cannot see them and their events are silently discarded (ADR-0015): "
            + string.Join(", ", offenders));
    }

    // A DbContext that does not map the outbox writes its aggregates and drops their events on the
    // floor — quietly, with no error anywhere. The interceptor is attached to every context by one
    // open-generic registration, so the mapping is the only thing a new context can still forget.
    [Fact]
    public void EveryDbContext_MapsTheOutbox()
    {
        var contexts = TypesOf(n => n.StartsWith("FlowOS.", StringComparison.Ordinal))
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(DbContext).IsAssignableFrom(t))
            .ToList();

        Assert.NotEmpty(contexts);

        var offenders = contexts
            .Where(t => !MapsOutbox(t))
            .Select(t => t.FullName)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "These DbContexts do not call builder.AddOutbox() in OnModelCreating, so aggregates saved "
            + "through them raise events that nothing records (ADR-0015): " + string.Join(", ", offenders));
    }

    // Read the IL rather than the model: building the model needs a live provider and a connection
    // string, which an architecture test has no business owning. The call is what we are asserting.
    private static bool MapsOutbox(Type contextType)
    {
        var onModelCreating = contextType.GetMethod(
            "OnModelCreating",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
            [typeof(ModelBuilder)]);

        if (onModelCreating is null || onModelCreating.DeclaringType != contextType)
        {
            return false;
        }

        var body = onModelCreating.GetMethodBody();
        if (body is null)
        {
            return false;
        }

        var il = body.GetILAsByteArray() ?? [];
        var module = contextType.Module;

        for (var i = 0; i + 4 < il.Length; i++)
        {
            // 0x28 = call, 0x6F = callvirt — each followed by a 4-byte metadata token of the callee.
            // The token must be resolved IN THE CALLER'S MODULE: metadata tokens are per-module, so
            // comparing against a token read in this test's own assembly can never match, and the
            // guard would report every context as an offender (it did).
            if (il[i] is not (0x28 or 0x6F))
            {
                continue;
            }

            var token = BitConverter.ToInt32(il, i + 1);
            MethodBase? callee;
            try
            {
                callee = module.ResolveMethod(token);
            }
            catch (ArgumentException)
            {
                continue;  // not a method token — the byte happened to look like a call opcode
            }

            if (callee?.Name == nameof(OutboxModelBuilderExtensions.AddOutbox)
                && callee.DeclaringType == typeof(OutboxModelBuilderExtensions))
            {
                return true;
            }
        }

        return false;
    }
}
