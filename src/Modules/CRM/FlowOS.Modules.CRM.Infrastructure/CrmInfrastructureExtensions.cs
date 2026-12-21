// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.CRM.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Modules.CRM.Infrastructure;

public static class CrmInfrastructureExtensions
{
    public static IServiceCollection AddCrmInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("CRM")
            ?? configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException(
                "Connection string 'CRM' or fallback 'Platform' is required but not configured.");

        services.AddDbContext<CrmDbContext>(options =>
            options.UseNpgsql(FlowOS.BuildingBlocks.Infrastructure.Persistence.FlowOsNpgsql.DataSource(connectionString), npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "crm")));

        services.AddScoped<IClientRepository, ClientRepository>();
        services.AddScoped<IEmptinessProbe, CrmClientEmptinessProbe>();
        services.AddScoped<ICrmLinkedClientIdsResolver, CrmLinkedClientIdsResolver>();
        services.AddScoped<ITenantWriteBasis, TenantWriteBasis>();
        services.AddScoped<ISpaceWriteCandidates, SpaceStudentCandidates>();
        services.AddScoped<ISpaceActiveLinkedStudents, SpaceActiveLinkedStudents>();
        services.AddScoped<FlowOS.Modules.CRM.Application.PlatformAdmin.GetStudioStudentCountForOperatorHandler>();
        services.AddScoped<IEmptinessProbe, ClientInvitationEmptinessProbe>();
        services.AddScoped<IClientInvitationRepository, ClientInvitationRepository>();
        services.AddScoped<InviteClientAsStudentHandler>();
        services.AddScoped<AcceptClientInvitationHandler>();
        services.AddScoped<GetInvitationByTokenQuery>();
        services.AddScoped<CreateClientHandler>();
        services.AddScoped<ParseClientImportHandler>();
        services.AddScoped<ConfirmClientImportHandler>();
        services.AddScoped<CreateAnonymousVisitorHandler>();
        services.AddScoped<InactivateClientHandler>();
        services.AddScoped<ReactivateClientHandler>();
        services.AddScoped<BlockClientHandler>();
        services.AddScoped<UnblockClientHandler>();
        services.AddScoped<UpdateClientProfileHandler>();
        services.AddScoped<SetClientNoteHandler>();
        services.AddScoped<ExportClientNotesHandler>();
        services.AddScoped<GiveMarketingConsentHandler>();
        services.AddScoped<WithdrawMarketingConsentHandler>();
        services.AddScoped<ExportMarketingConsentsHandler>();
        services.AddScoped<GetClientQueryHandler>();
        services.AddScoped<GetClientsByIdsQueryHandler>();
        services.AddScoped<GetTenantClientsInWindowQueryHandler>();
        services.AddScoped<SearchClientsQueryHandler>();
        services.AddScoped<EraseClientDataHandler>();
        services.AddScoped<MergeClientsHandler>();
        services.AddScoped<GetMergeCandidatesQueryHandler>();
        services.AddScoped<ResolveOrCreateLinkedClientHandler>();
        services.AddScoped<ResolveOrCreateUnlinkedClientHandler>();
        services.AddScoped<BackfillClientPhoneHandler>();
        services.AddScoped<MoveClientLinksOnMergeHandler>();

        return services;
    }
}
