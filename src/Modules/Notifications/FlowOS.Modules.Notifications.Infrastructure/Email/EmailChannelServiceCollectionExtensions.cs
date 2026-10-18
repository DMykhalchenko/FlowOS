// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Notifications.Infrastructure.Email;

// #8027 — the e-mail channel as ONE registration, so a test can resolve it: `IEmailSender` is the recipient policy in front of the real SMTP sender, never
// the SMTP sender directly. A registration that bypassed the policy would be a guard that guards nothing and a green build around it.
public static class EmailChannelServiceCollectionExtensions
{
    public static IServiceCollection AddEmailChannel(this IServiceCollection services)
    {
        services.AddScoped<SmtpEmailSender>();
        services.AddSingleton<IEmailSink, SmtpEmailSink>();
        services.AddScoped<IEmailSender>(sp => new RecipientPolicyEmailSender(
            sp.GetRequiredService<SmtpEmailSender>(),
            sp.GetRequiredService<IOptions<EmailOptions>>(),
            sp.GetRequiredService<IEmailSink>(),
            sp.GetRequiredService<ILogger<RecipientPolicyEmailSender>>()));
        return services;
    }
}
