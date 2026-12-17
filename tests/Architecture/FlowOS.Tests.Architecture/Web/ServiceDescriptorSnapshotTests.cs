// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// The check behind moving registrations out of Program.cs (#11377): a registration that changes lifetime, disappears or
/// changes its place among registrations of the SAME service type changes the app silently. This writes what the real
/// host registers to a file, so a layer of the stack can be proven with a plain diff of the file taken before and after it.
///
/// Run it with <c>FLOWOS_DUMP_SERVICE_DESCRIPTORS=&lt;path&gt;</c>; without that variable it only checks that the capture works.
/// One line per descriptor: <c>ServiceType | Lifetime | Implementation</c>. Descriptors are grouped by service type (sorted by
/// name) and keep their registration order inside the group, because that order is what an <c>IEnumerable&lt;T&gt;</c> consumer
/// and a «last one wins» consumer see; the order between DIFFERENT service types is not observable and may change when a
/// registration moves. A factory is written as <c>factory</c> (a lambda's name changes when it moves), an instance as
/// <c>instance:Type</c>. The first line is the descriptor count, the second the count per lifetime.
///
/// One order IS observable across service types: the outbox delivers an event to its subscribers in registration order, and a
/// subscriber is chosen by the <c>EventType</c> it declares, not by its service type. So the file ends with one
/// <c>outbox EventType: A &gt; B</c> line per event type, read from the handlers the host really resolves; moving a handler into
/// an extension must leave those lines as they were.
/// </summary>
public sealed class ServiceDescriptorSnapshotTests
{
    private const string DumpPathVariable = "FLOWOS_DUMP_SERVICE_DESCRIPTORS";

    [Fact]
    public void TheHostsRegistrations_AreCapturedAndWrittenWhenAskedFor()
    {
        using var factory = new ScopeGraphWebFactory();
        var lines = Describe(factory.CapturedServices);

        Assert.True(lines.Count > 500, $"only {lines.Count} descriptors captured; the capture is not reading Program.cs's collection.");

        var path = Environment.GetEnvironmentVariable(DumpPathVariable);
        if (!string.IsNullOrWhiteSpace(path))
        {
            var counts = factory.CapturedServices
                .GroupBy(d => d.Lifetime)
                .OrderBy(g => g.Key)
                .Select(g => $"{g.Key}={g.Count()}");

            File.WriteAllLines(
                path,
                new[] { $"descriptors: {lines.Count}", $"lifetimes: {string.Join(' ', counts)}" }.Concat(lines).Concat(OutboxOrder(factory)));
        }
    }

    [Fact]
    public void Describe_KeepsTheRegistrationOrderInsideAServiceType_AndSortsTheTypes()
    {
        var services = new ServiceCollection();
        services.AddScoped<IB, B2>();
        services.AddSingleton<IA, A1>();
        services.AddScoped<IB, B1>();
        services.AddTransient<IA>(_ => new A1());

        var lines = Describe(services);

        Assert.Collection(
            lines,
            l => Assert.EndsWith("IA | Singleton | " + typeof(A1), l),
            l => Assert.EndsWith("IA | Transient | factory", l),
            l => Assert.EndsWith("IB | Scoped | " + typeof(B2), l),
            l => Assert.EndsWith("IB | Scoped | " + typeof(B1), l));
    }

    private static IEnumerable<string> OutboxOrder(ScopeGraphWebFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        return scope.ServiceProvider.GetServices<IOutboxEventHandler>()
            .GroupBy(h => h.EventType, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => $"outbox {g.Key}: {string.Join(" > ", g.Select(h => h.GetType().ToString()))}")
            .ToList();
    }

    private static List<string> Describe(IEnumerable<ServiceDescriptor> descriptors) =>
        descriptors
            .Select((d, index) => (Descriptor: d, Index: index))
            .OrderBy(x => x.Descriptor.ServiceType.ToString(), StringComparer.Ordinal)
            .ThenBy(x => x.Index)
            .Select(x => $"{x.Descriptor.ServiceType} | {x.Descriptor.Lifetime} | {Implementation(x.Descriptor)}")
            .ToList();

    private static string Implementation(ServiceDescriptor d)
    {
        var key = d.IsKeyedService ? $" [key {d.ServiceKey}]" : string.Empty;
        if (d.IsKeyedService)
        {
            return (d.KeyedImplementationType?.ToString() ?? (d.KeyedImplementationInstance is { } i ? $"instance:{i.GetType()}" : "factory")) + key;
        }

        return d.ImplementationType?.ToString() ?? (d.ImplementationInstance is { } inst ? $"instance:{inst.GetType()}" : "factory");
    }

    private interface IA;

    private interface IB;

    private sealed class A1 : IA;

    private sealed class B1 : IB;

    private sealed class B2 : IB;
}
