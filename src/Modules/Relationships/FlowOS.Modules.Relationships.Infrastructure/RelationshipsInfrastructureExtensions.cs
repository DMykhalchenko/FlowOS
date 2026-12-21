// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Modules.Relationships.Infrastructure;

public static class RelationshipsInfrastructureExtensions
{
    public static IServiceCollection AddRelationshipsInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException(
                "Connection string 'Platform' is required but not configured.");

        services.AddDbContext<RelationshipsDbContext>(options =>
            options.UseNpgsql(FlowOS.BuildingBlocks.Infrastructure.Persistence.FlowOsNpgsql.DataSource(connectionString), npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")));

        services.AddScoped<IStudentProfileRepository, EfStudentProfileRepository>();
        services.AddScoped<IEdgeRepository, EfEdgeRepository>();
        services.AddScoped<IPlatformWriteBasis, PlatformWriteBasis>();
        services.AddScoped<ITeacherClientRepository, EfTeacherClientRepository>();
        services.AddScoped<IPractitionerStudentFact, PractitionerClientActStudentFact>();
        services.AddScoped<ISessionInterestRequestRepository, EfSessionInterestRequestRepository>();
        services.AddScoped<ITeacherStudentInvitationRepository, EfTeacherStudentInvitationRepository>();
        services.AddScoped<ICollaborationRecommendationRepository, EfCollaborationRecommendationRepository>();
        services.AddScoped<IContactRequestRepository, EfContactRequestRepository>();
        services.AddScoped<ITeacherSeekRepository, EfTeacherSeekRepository>();
        services.AddScoped<ISpaceResponseWriteBasis, SpaceResponseWriteBasis>();

        services.AddScoped<ProvisionStudentProfileHandler>();
        services.AddScoped<SetEdgeContactDisclosureHandler>();
        services.AddScoped<SetStudentContactSharingHandler>();
        services.AddScoped<GetStudentContactForTeacherHandler>();
        services.AddScoped<GetStudentContactForSpaceHandler>();
        services.AddScoped<ActivateStudentFacetHandler>();
        services.AddScoped<SetStudentDisciplinePreferencesHandler>();
        services.AddScoped<SetStudentLocationHandler>();
        services.AddScoped<SetStudentDisplayNameHandler>();
        services.AddScoped<GetStudentProfileHandler>();
        services.AddScoped<ExportStudentProfileHandler>();
        services.AddScoped<EraseStudentProfileHandler>();
        services.AddScoped<EstablishTeacherEdgeHandler>();
        services.AddScoped<SeverTeacherEdgeHandler>();
        services.AddScoped<FollowStudioHandler>();
        services.AddScoped<UnfollowStudioHandler>();
        services.AddScoped<RevokeRelationshipChannelHandler>();
        services.AddScoped<GetStudentsForTeacherHandler>();
        services.AddScoped<GetTeachersWithOpenChannelForStudentHandler>();
        services.AddScoped<IsOpenTeacherEdgeHandler>();
        services.AddScoped<GetNewStudentsForTeacherHandler>();
        services.AddScoped<AddEventParticipantToClientBaseHandler>();
        services.AddScoped<FollowActorHandler>();
        services.AddScoped<UnfollowActorHandler>();
        services.AddScoped<GetFollowedActorsHandler>();
        services.AddScoped<GetFollowersHandler>();
        services.AddScoped<CountStudioFollowersHandler>();
        services.AddScoped<CountActorFollowersHandler>();
        services.AddScoped<IsFollowingHandler>();
        services.AddScoped<BlockFollowerHandler>();
        services.AddScoped<UnblockFollowerHandler>();
        services.AddScoped<AppendTeacherClientActHandler>();
        services.AddScoped<SetTeacherClientVisibilityHandler>();
        services.AddScoped<SetTeacherClientNoteHandler>();
        services.AddScoped<ScrubTeacherClientProfilesHandler>();
        services.AddScoped<GetTeacherClientNoteHandler>();
        services.AddScoped<GetClientRelationshipsForTeacherHandler>();
        services.AddScoped<GetStudentActsWithTeacherHandler>();
        // #6232 — session-interest requests. RequestSessionInterestHandler also needs IPractitionerExistenceProbe,
        // which the Practitioner module registers; the Web host composes the two.
        services.AddScoped<RequestSessionInterestHandler>();
        // #12147 layer 2b — «Шукаю». Also needs ICityReference, which the Platform module registers.
        services.AddScoped<SeekSessionHandler>();
        services.AddScoped<AcknowledgeSessionInterestHandler>();
        services.AddScoped<LinkSessionInterestToSessionHandler>();
        services.AddScoped<DeclineSessionInterestHandler>();
        services.AddScoped<DeclineSpaceSessionInterestHandler>();
        services.AddScoped<WithdrawSessionInterestHandler>();
        // #12147 «Мої запити»: «Подовжити на 30 днів» and the student's own «Шукаю» list.
        services.AddScoped<RenewSessionInterestHandler>();
        services.AddScoped<GetStudentSeekRequestsHandler>();
        services.AddScoped<GetSessionRequestAnswerableHandler>();
        services.AddScoped<ExpireSessionInterestRequestsHandler>();
        // «Шукаю», kind 2 (#12156): a space looks for a teacher.
        services.AddScoped<PublishTeacherSeekRequestHandler>();
        services.AddScoped<WithdrawTeacherSeekRequestHandler>();
        services.AddScoped<ExpireTeacherSeekRequestsHandler>();
        services.AddScoped<RespondToTeacherSeekRequestHandler>();
        services.AddScoped<DismissTeacherSeekRequestHandler>();
        services.AddScoped<ChangeTeacherSeekRequestHandler>();
        services.AddScoped<RenewTeacherSeekRequestHandler>();
        services.AddScoped<GetOpenTeacherSeekRequestsForSpaceHandler>();
        services.AddScoped<GetTeacherSeekRespondersHandler>();
        services.AddScoped<ScrubLapsedTeacherStudentInvitationsHandler>();
        services.AddScoped<GetPractitionerOpenInterestRequestsHandler>();
        // #7464 / DEC-270 — demand for a space, aggregates from 3 people without names.
        services.AddScoped<ISpaceDemandReader, EfSpaceDemandReader>();
        services.AddScoped<GetSpaceDemandHandler>();
        // #12147 layer 14 — the public «Попит».
        services.AddScoped<IPublicDemandReader, EfPublicDemandReader>();
        services.AddScoped<GetPublicDemandHandler>();
        services.AddScoped<GetStudentInterestRequestsHandler>();
        // #12147 layer 15 — the memory of the match notice.
        services.AddScoped<ISeekMatchNoticeRepository, EfSeekMatchNoticeRepository>();
        // #6652 — teacher's personal student invitation.
        services.AddScoped<InviteStudentAsTeacherHandler>();
        services.AddScoped<AcceptTeacherStudentInvitationHandler>();
        services.AddScoped<RevokeTeacherStudentInvitationHandler>();
        services.AddScoped<GetPendingStudentInvitationsForTeacherHandler>();
        services.AddScoped<PreviewTeacherStudentInvitationHandler>();
        // #6775/#6776 — collaboration recommendations. RecommendCollaborationHandler also needs
        // IStudioCollaborationProbe, which the Practitioner module registers; the Web host composes the two.
        services.AddScoped<RecommendCollaborationHandler>();
        services.AddScoped<DismissCollaborationRecommendationHandler>();
        services.AddScoped<ExpireCollaborationRecommendationsHandler>();
        services.AddScoped<SupersedeCollaborationRecommendationsHandler>();
        services.AddScoped<AnonymiseCollaborationRecommendationsHandler>();
        services.AddScoped<GetMyCollaborationRecommendationsHandler>();
        services.AddScoped<SendContactRequestHandler>();
        services.AddScoped<OpenContactRequestHandler>();
        services.AddScoped<DeclineContactRequestHandler>();
        services.AddScoped<AnonymiseContactRequestsHandler>();
        services.AddScoped<ExpireContactRequestsHandler>();
        services.AddScoped<OfferContactOnceHandler>();
        services.AddScoped<ExpireContactOffersHandler>();
        services.AddScoped<ContactOfferHandlers>();
        services.AddScoped<GetContactAskStateHandler>();
        services.AddScoped<GetContactRequestForStudentHandler>();
        services.AddScoped<GetRecommendationForRecipientHandler>();

        services.AddScoped<IEmptinessProbe, StudentProfileEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, FollowEdgeEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, FollowBlockEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, TeacherStudentEdgeEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, TeacherClientActEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, TeacherSeekEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, TeacherClientProfileEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, SessionInterestRequestEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, SeekMatchNoticeEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, TeacherStudentInvitationEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, CollaborationRecommendationEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, ContactRequestEmptinessProbe>();

        return services;
    }
}
