// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.BuildingBlocks.Infrastructure.Workers;

namespace FlowOS.Web;

internal static class TestHostBackgroundWork
{
    private const string Setting = "Testing:BackgroundWork";

    // #13880: most test hosts have no database behind most contexts, and each worker ticking against nothing wrote errors
    // into the CI log until a real failure could not be found in it. A test that needs delivery sets the flag with
    // UseSetting. Only the "Test" environment is ever touched.
    public static void QuietTestHost(this IServiceCollection services, IHostEnvironment environment, IConfiguration configuration)
    {
        if (!environment.IsEnvironment("Test") || configuration.GetValue<bool>(Setting))
            return;

        services.RemoveBackgroundWork();
    }

    // For a test host that runs as Production, Staging or Container: its factory asks, the application never does.
    public static void RemoveBackgroundWork(this IServiceCollection services, params Type[] kept)
    {
        foreach (var descriptor in services.Where(d => IsBackgroundWork(d) && !kept.Contains(TypeOf(d))).ToList())
            services.Remove(descriptor);
    }

    private static bool IsBackgroundWork(ServiceDescriptor descriptor)
    {
        if (descriptor.ServiceType != typeof(IHostedService) || descriptor.IsKeyedService)
            return false;

        var type = TypeOf(descriptor);
        return type is not null
            && (typeof(PeriodicWorker).IsAssignableFrom(type)
                || type == typeof(OutboxNotifyListener)
                || type == typeof(FlowOS.Web.WhatsNew.ReleasePublicationWorker));
    }

    // A factory registration names its type only in the delegate's return type.
    private static Type? TypeOf(ServiceDescriptor descriptor) =>
        descriptor.ImplementationType ?? descriptor.ImplementationFactory?.GetType().GenericTypeArguments[^1];
}
