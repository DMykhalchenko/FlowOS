// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Net;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.DeveloperPlatform.Application.Webhooks;
using FlowOS.Modules.DeveloperPlatform.Infrastructure.Webhooks;
using Microsoft.Extensions.DependencyInjection.Extensions;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.DeveloperPlatform.Application.Access;
using FlowOS.Modules.DeveloperPlatform.Application.Installations;
using FlowOS.Modules.DeveloperPlatform.Application.Accounts;
using FlowOS.Modules.DeveloperPlatform.Application.Apps;
using FlowOS.Modules.DeveloperPlatform.Application.Consent;
using FlowOS.Modules.DeveloperPlatform.Application.DeveloperConsole;
using FlowOS.Modules.DeveloperPlatform.Application.Operator;
using FlowOS.Modules.DeveloperPlatform.Application.Misconduct;
using FlowOS.Modules.DeveloperPlatform.Application.StudioApps;
using FlowOS.Modules.DeveloperPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Modules.DeveloperPlatform.Infrastructure;

public static class DeveloperPlatformInfrastructureExtensions
{
    public static IServiceCollection AddDeveloperPlatformInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException(
                "Connection string 'Platform' is required but not configured.");

        services.AddDbContext<DeveloperPlatformDbContext>(options =>
            options.UseNpgsql(FlowOS.BuildingBlocks.Infrastructure.Persistence.FlowOsNpgsql.DataSource(connectionString), npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")));

        services.AddScoped<IDeveloperAccountRepository, EfDeveloperAccountRepository>();
        services.AddScoped<IAppRegistrationRepository, EfAppRegistrationRepository>();
        services.AddScoped<ITenantAppInstallationRepository, EfTenantAppInstallationRepository>();
        services.AddScoped<IApiAccessStore, EfApiAccessStore>();
        services.AddScoped<IAppMisconductRepository, EfAppMisconductRepository>();
        services.AddScoped<RegisterDeveloperHandler>();
        services.AddScoped<SetDeveloperSelfSuspensionHandler>();
        services.AddScoped<ListDevelopersForOperatorHandler>();
        services.AddScoped<ListVersionsForOperatorHandler>();
        services.AddScoped<ApproveAppVersionHandler>();
        services.AddScoped<RejectAppVersionHandler>();
        services.AddScoped<VerifyDeveloperHandler>();
        services.AddScoped<SuspendDeveloperHandler>();
        services.AddScoped<ReinstateDeveloperHandler>();
        services.AddScoped<RegisterAppHandler>();
        services.AddScoped<SetAppRedirectUriHandler>();
        services.AddScoped<SetAppWebhookUrlHandler>();
        services.AddScoped<IssueAppClientSecretHandler>();
        services.AddScoped<RetireAppClientSecretHandler>();
        services.AddScoped<AddAppVersionHandler>();
        services.AddScoped<SetAppVisibilityHandler>();
        services.AddScoped<DeprecateAppVersionHandler>();
        services.AddScoped<RespondToAppReportHandler>();
        services.AddScoped<ListReportsForOperatorHandler>();
        services.AddScoped<FileAppReportHandler>();
        services.AddScoped<DecideAppReportHandler>();
        services.AddScoped<ReadDeveloperConsoleHandler>();
        services.AddScoped<ListStudioAppsHandler>();
        services.AddScoped<ReadStudioAppHandler>();
        services.AddScoped<RevokeStudioAppHandler>();
        services.AddScoped<ReportStudioAppHandler>();
        services.AddScoped<IssueApiTokensHandler>();
        services.AddScoped<ResolveApiCallerHandler>();
        services.AddScoped<DescribeConsentHandler>();
        services.AddScoped<AllowConsentHandler>();
        services.AddScoped<IOutboxEventHandler, ForceRevokeOnDeveloperSuspendedHandler>();
        services.AddScoped<IOutboxEventHandler, ForceRevokeOnSecurityReportHandler>();
        services.AddScoped<IOutboxEventHandler, ForceRevokeOnRevocationDecidedHandler>();
        services.AddScoped<IWebhookDeliveryRepository, EfWebhookDeliveryRepository>();
        services.AddScoped<DispatchDueWebhooksHandler>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddOptions<WebhookSigningOptions>().BindConfiguration(WebhookSigningOptions.SectionName);
        services.AddHttpClient<IWebhookSender, WebhookSender>(client => client.Timeout = TimeSpan.FromSeconds(10))
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                // Checked where the connection is made (DNS may move after registration); a redirect or a proxy would pass it by.
                ConnectCallback = static (context, ct) => PublicAddressConnection.ConnectAsync(
                    context.DnsEndPoint.Host,
                    context.DnsEndPoint.Port,
                    static (host, token) => Dns.GetHostAddressesAsync(host, token),
                    PublicAddressConnection.ConnectSocketAsync,
                    static host => new HttpRequestException("developer_platform.webhook_host_not_public"),
                    ct),
                AllowAutoRedirect = false,
                UseProxy = false,
            });
        services.AddHeartbeatWorker<WebhookDeliveryWorker>("webhook-delivery", WebhookDeliveryWorker.TickInterval);
        services.AddScoped<IEmptinessProbe, DeveloperAccountEmptinessProbe>();

        return services;
    }
}
