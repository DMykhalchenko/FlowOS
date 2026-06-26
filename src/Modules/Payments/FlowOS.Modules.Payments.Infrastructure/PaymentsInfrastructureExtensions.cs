using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Infrastructure.LiqPay;
using FlowOS.Modules.Payments.Infrastructure.Monobank;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Modules.Payments.Infrastructure;

public static class PaymentsInfrastructureExtensions
{
    public static IServiceCollection AddPaymentsInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Payments")
            ?? configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException(
                "Connection string 'Payments' or fallback 'Platform' is required but not configured.");

        services.AddDbContext<PaymentsDbContext>(options => options.UseNpgsql(connectionString));

        var privateKey = configuration["LiqPay:PrivateKey"] ?? string.Empty;
        services.AddSingleton<ILiqPaySignatureService>(_ => new LiqPaySignatureService(privateKey));

        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<GenerateLiqPayCheckoutHandler>();
        services.AddScoped<ProcessLiqPayCallbackHandler>();
        services.AddScoped<GetTenantPaymentsQueryHandler>();
        services.AddScoped<GetPendingPaymentsForHostQueryHandler>();
        services.AddScoped<AcceptPaymentHandler>();
        services.AddScoped<RefundPaymentHandler>();
        services.AddScoped<RecordOfflinePaymentHandler>();

        services.AddHttpClient<MonobankPublicKeyCache>();
        services.AddSingleton<IMonobankPublicKeyCache>(sp =>
            sp.GetRequiredService<MonobankPublicKeyCache>());
        services.AddSingleton<IMonobankSignatureService, MonobankSignatureService>();

        var monoToken = configuration["Monobank:Token"] ?? string.Empty;
        services.AddHttpClient<IMonobankApiClient, MonobankApiClient>(client =>
        {
            if (!string.IsNullOrWhiteSpace(monoToken))
                client.DefaultRequestHeaders.Add("X-Token", monoToken);
        });

        services.AddScoped<CreateMonobankInvoiceHandler>();
        services.AddScoped<ProcessMonobankCallbackHandler>();

        return services;
    }
}
