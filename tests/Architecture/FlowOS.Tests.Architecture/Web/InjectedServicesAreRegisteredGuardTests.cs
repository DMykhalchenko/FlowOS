// SPDX-License-Identifier: Apache-2.0
using System.Reflection;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #13200 — a component test registers a fake for what the component injects, so it stays green when the host registers
/// nothing and the real page does not render. This reads every <c>@inject</c> / <c>[Inject]</c> of the host's components and
/// asks the host's own container whether it can give each one.
/// </summary>
public sealed class InjectedServicesAreRegisteredGuardTests
{
    [Fact]
    public void EveryServiceAComponentInjects_IsRegisteredByTheHost()
    {
        using var factory = new ScopeGraphWebFactory();
        var registered = factory.Services.GetRequiredService<IServiceProviderIsService>();
        var keyed = factory.Services.GetRequiredService<IServiceProviderIsKeyedService>();
        var injections = Injections().ToList();

        var missing = injections
            .Where(i => i.Key is null ? !registered.IsService(i.Service) : !keyed.IsKeyedService(i.Service, i.Key))
            .Select(i => $"{i.Component.Name}: {i.Service}")
            .Order(StringComparer.Ordinal)
            .ToList();

        // The control: a reflection that stopped finding injections would pass with nothing checked.
        Assert.True(injections.Count > 500, $"only {injections.Count} injections found; the scan is not reading the components.");
        Assert.False(registered.IsService(typeof(INobodyRegisters)));
        Assert.True(missing.Count == 0, "The host registers no service for:\n" + string.Join('\n', missing));
    }

    private static IEnumerable<(Type Component, Type Service, object? Key)> Injections() =>
        HostAssemblies()
            .SelectMany(a => a.GetTypes())
            .Where(t => typeof(IComponent).IsAssignableFrom(t) && !t.IsAbstract)
            .SelectMany(component => InjectedProperties(component)
                .Select(p => (component, p.Property.PropertyType, p.Attribute.Key)));

    // A base class's private [Inject] property is not listed on the derived type, so the chain is walked.
    private static IEnumerable<(PropertyInfo Property, InjectAttribute Attribute)> InjectedProperties(Type component)
    {
        for (var type = component; type is not null; type = type.BaseType)
        {
            const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            foreach (var property in type.GetProperties(Declared))
            {
                if (property.GetCustomAttribute<InjectAttribute>() is { } attribute)
                {
                    yield return (property, attribute);
                }
            }
        }
    }

    private static IEnumerable<Assembly> HostAssemblies()
    {
        var host = typeof(Program).Assembly;
        return host.GetReferencedAssemblies()
            .Where(n => n.Name!.StartsWith("FlowOS.", StringComparison.Ordinal))
            .Select(Assembly.Load)
            .Prepend(host);
    }

    private interface INobodyRegisters;
}
