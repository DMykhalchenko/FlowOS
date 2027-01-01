// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Relationships;

/// <summary>The host-only registrations of the Relationships area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class RelationshipsWebExtensions
{
    public static IServiceCollection AddRelationshipsWeb(this IServiceCollection services, IConfiguration configuration)
    {
        // #12147 layer 3 — the «Шукаю» form (D52-X63): its reads and the one write, each in a scope of its own (ADR-0014).
        services.AddScoped<FlowOS.Web.Relationships.ISeekFormClient, FlowOS.Web.Relationships.SeekFormClient>();
        services.AddScoped<FlowOS.Web.Relationships.ISeekFormReader, FlowOS.Web.Relationships.SeekFormReader>();
        services.AddScoped<FlowOS.Web.Relationships.ISeekRequestSender, FlowOS.Web.Relationships.SeekFormClient>();

        services.AddScoped<FlowOS.Web.Relationships.IPublicDemandClient, FlowOS.Web.Relationships.PublicDemandClient>();

        services.AddScoped<FlowOS.Web.Relationships.IPublicTeacherSeekClient, FlowOS.Web.Relationships.PublicTeacherSeekClient>();

        services.AddScoped<FlowOS.Web.Relationships.SeekMatchSweep>();

        services.AddScoped<FlowOS.Web.Relationships.IMySeekRequestsClient, FlowOS.Web.Relationships.MySeekRequestsClient>();

        // #12147 layer 20 — «Усі дати ›» of a class of a series (boards DetailSeries, DetailSeriesDates).
        services.AddScoped<FlowOS.Web.Relationships.ISeriesDatesClient, FlowOS.Web.Relationships.SeriesDatesClient>();

        services.AddScoped<FlowOS.Web.Relationships.IContactAskClient, FlowOS.Web.Relationships.ContactAskClient>();

        services.AddScoped<FlowOS.Web.Relationships.IContactAskAnswerClient, FlowOS.Web.Relationships.ContactAskAnswerClient>();

        services.AddScoped<FlowOS.Web.Relationships.IContactOfferClient, FlowOS.Web.Relationships.ContactOfferClient>();

        services.AddScoped<FlowOS.Web.Relationships.ITeacherStudentEdgeClient, FlowOS.Web.Relationships.TeacherStudentEdgeClient>();

        services.AddSingleton<FlowOS.Web.Relationships.TeacherInvitationRateLimiter>();

        services.AddScoped<FlowOS.Web.Relationships.ITeacherStudentInvitationClient, FlowOS.Web.Relationships.TeacherStudentInvitationClient>();

        services.AddScoped<FlowOS.Web.Relationships.ISessionInterestClient, FlowOS.Web.Relationships.SessionInterestClient>();

        services.AddScoped<FlowOS.Web.Relationships.ISpaceSessionRequestClient, FlowOS.Web.Relationships.SpaceSessionRequestClient>();

        services.AddScoped<FlowOS.Web.Relationships.ISpaceDemandClient, FlowOS.Web.Relationships.SpaceDemandClient>();

        services.AddScoped<FlowOS.Web.Relationships.ISpaceTeacherSeekClient, FlowOS.Web.Relationships.SpaceTeacherSeekClient>();

        services.AddScoped<FlowOS.Web.Relationships.ISpaceLeadClient, FlowOS.Web.Relationships.SpaceLeadClient>();

        services.AddScoped<FlowOS.Web.Relationships.ITeacherSeekInboxClient, FlowOS.Web.Relationships.TeacherSeekInboxClient>();

        services.AddScoped<FlowOS.Web.Relationships.TeacherSeekReach>();

        services.AddScoped<FlowOS.Web.Relationships.TeacherSeekSweep>();

        services.AddScoped<FlowOS.Web.Relationships.IFollowedPractitionersClient, FlowOS.Web.Relationships.FollowedPractitionersClient>();

        services.AddScoped<FlowOS.Web.Relationships.IProposeSessionClient, FlowOS.Web.Relationships.ProposeSessionClient>();

        services.AddScoped<FlowOS.Web.Relationships.ProposeSessionState>();

        services.AddScoped<FlowOS.Web.Relationships.ICollaborationRecommendationClient, FlowOS.Web.Relationships.CollaborationRecommendationClient>();

        return services;
    }
}
