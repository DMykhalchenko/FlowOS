// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Conversations;

/// <summary>The host-only registrations of the Conversations area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class ConversationsWebExtensions
{
    public static IServiceCollection AddConversationsWeb(this IServiceCollection services, IConfiguration configuration)
    {
        // #7459 (A6) — the «Вхідні» conversations, composed with names and the space's authority.
        services.AddScoped<FlowOS.Web.Conversations.IConversationsClient, FlowOS.Web.Conversations.ConversationsClient>();

        services.AddScoped<FlowOS.Web.Conversations.ITeamChatClient, FlowOS.Web.Conversations.TeamChatClient>();

        services.AddScoped<FlowOS.Web.Conversations.ITeamChatSettingsClient, FlowOS.Web.Conversations.TeamChatSettingsClient>();

        services.AddScoped<FlowOS.Web.Conversations.ISendToBookedClient, FlowOS.Web.Conversations.SendToBookedClient>();

        services.AddScoped<FlowOS.Web.Conversations.IOwnClassBroadcastClient, FlowOS.Web.Conversations.OwnClassBroadcastClient>();

        services.AddScoped<FlowOS.Modules.Conversations.Application.IClassBroadcastAuthority, FlowOS.Web.Conversations.ClassBroadcastAuthority>();

        services.AddScoped<FlowOS.Web.Conversations.IUserTemplatesClient, FlowOS.Web.Conversations.UserTemplatesClient>();

        services.AddScoped<FlowOS.Modules.Conversations.Application.ISupportOperatorNameReader, FlowOS.Web.Conversations.SupportOperatorNameReader>();

        // D52-X60a (#12102) — the founder's welcome: queued by the doors that make an account or a role, in the request's language. The account is per stand (env), absent = off.
        services.Configure<FlowOS.Web.Conversations.FounderWelcomeOptions>(
            configuration.GetSection(FlowOS.Web.Conversations.FounderWelcomeOptions.SectionName));

        services.AddSingleton<FlowOS.Web.Conversations.FounderWelcome>();

        return services;
    }
}
