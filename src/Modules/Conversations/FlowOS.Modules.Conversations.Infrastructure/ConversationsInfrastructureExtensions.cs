// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Conversations.Application;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Infrastructure.Persistence;
using FlowOS.Modules.Conversations.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FlowOS.Modules.Conversations.Infrastructure;

public static class ConversationsInfrastructureExtensions
{
    public static IServiceCollection AddConversationsModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Conversations")
            ?? configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException(
                "Connection string 'Conversations' or fallback 'Platform' is required but not configured.");

        services.AddDbContext<ConversationsDbContext>(options =>
            options.UseNpgsql(FlowOS.BuildingBlocks.Infrastructure.Persistence.FlowOsNpgsql.DataSource(connectionString), npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")));

        services.TryAddSingleton(TimeProvider.System);

        services.AddScoped<IConversationRepository, EfConversationRepository>();
        services.AddScoped<ITeamConversationRepository, EfTeamConversationRepository>();
        services.AddScoped<ITeamChatSettingRepository, EfTeamChatSettingRepository>();
        services.AddScoped<SetTeamChatNotifyLevelHandler>();
        services.AddScoped<GetTeamChatNotifyLevelHandler>();
        services.AddScoped<TeamAccess>();
        services.AddScoped<PostTeamMessageHandler>();
        services.AddScoped<GetTeamThreadHandler>();
        services.AddScoped<MarkTeamReadHandler>();
        services.AddScoped<GetTeamThreadByIdHandler>();
        services.AddScoped<SearchTeamMessagesHandler>();
        services.AddScoped<ListTeamChatsHandler>();
        services.AddScoped<IUserMessageTemplateRepository, EfUserMessageTemplateRepository>();
        services.AddScoped<IEmptinessProbe, ConversationsEmptinessProbe>();

        // The policy and the access check are the ONLY places a basis is decided and a party is acted for (guarded by tests).
        services.AddScoped<WriteBasisPolicy>();
        services.AddScoped<PartyAccess>();

        services.AddScoped<SendMessageHandler>();
        services.AddScoped<SendAsPlatformHandler>();
        services.AddScoped<PostWelcomeHandler>();
        services.AddScoped<SupportInboxHandler>();
        services.AddScoped<SupportThreadHandler>();
        services.AddScoped<CloseSupportThreadHandler>();
        services.AddScoped<LinkSupportTaskHandler>();
        services.AddScoped<MarkConversationReadHandler>();
        services.AddScoped<SetConversationBlockHandler>();
        services.AddScoped<ReportConversationHandler>();
        services.AddScoped<ListConversationsHandler>();
        services.AddScoped<GetMessagesHandler>();
        services.AddScoped<SearchMessagesHandler>();
        services.AddScoped<ErasePersonHandler>();
        services.AddScoped<ExportConversationsHandler>();
        services.AddScoped<CreateUserTemplateHandler>();
        services.AddScoped<UpdateUserTemplateHandler>();
        services.AddScoped<DeleteUserTemplateHandler>();
        services.AddScoped<ListUserTemplatesHandler>();

        return services;
    }
}
