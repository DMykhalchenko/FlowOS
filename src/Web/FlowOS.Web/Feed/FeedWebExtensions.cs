// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Feed;

/// <summary>The host-only registrations of the Feed area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class FeedWebExtensions
{
    public static IServiceCollection AddFeedWeb(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<FlowOS.Web.Feed.IFeedReadState, FlowOS.Web.Feed.FeedReadState>();

        services.AddScoped<FlowOS.Web.Feed.StudentFeedSource>();

        services.AddScoped<FlowOS.Web.Feed.StudentCommitmentFeedSource>();

        // #13678 — the hint under a class that has just ended.
        services.AddScoped<FlowOS.Web.Feed.IWaiterHintClient, FlowOS.Web.Feed.WaiterHintClient>();
        services.AddScoped<FlowOS.Web.Feed.INextClassReader, FlowOS.Web.Feed.NextClassReader>();
        services.AddScoped<FlowOS.Web.Feed.INextClassClient, FlowOS.Web.Feed.NextClassClient>();

        services.AddScoped<FlowOS.Web.Feed.StudentQueuedFeedSource>();

        services.AddScoped<FlowOS.Web.Feed.TrustReflectionFeedSource>();
        services.AddScoped<FlowOS.Web.Feed.ITrustReflectionSource>(sp => sp.GetRequiredService<FlowOS.Web.Feed.TrustReflectionFeedSource>());

        services.AddScoped<FlowOS.Web.Feed.ClientsFeedSource>();

        services.AddScoped<FlowOS.Web.Feed.TeacherCommitmentFeedSource>();

        services.AddScoped<FlowOS.Web.Feed.HostCommitmentFeedSource>();

        services.AddScoped<FlowOS.Web.Feed.TeacherFeedSource>();

        services.AddScoped<FlowOS.Web.Feed.HostFeedSource>();

        services.AddScoped<FlowOS.Web.Feed.IMenuFactsReader, FlowOS.Web.Feed.MenuFactsReader>();

        services.AddScoped<FlowOS.Web.Feed.NewStudentsFeedSource>();

        services.AddScoped<FlowOS.Web.Feed.SpacesFeedSource>();

        services.AddScoped<FlowOS.Web.Feed.PaymentsFeedSource>();

        services.AddScoped<FlowOS.Web.Feed.TeacherPaymentsFeedSource>();

        // «Сторінки»/«Шляхи» feed sources removed with their cells (#6954): the catalogues read their clients
        // directly from ContentPagesSettingsBody / LearningPathsSettingsBody in the settings tree now.
        services.AddScoped<FlowOS.Web.Feed.EnrollmentsFeedSource>();

        services.AddScoped<FlowOS.Web.Feed.OrdersFeedSource>();

        services.AddScoped<FlowOS.Web.Feed.MembershipsFeedSource>();

        services.AddScoped<FlowOS.Web.Feed.HostLeasesFeedSource>();

        services.AddScoped<FlowOS.Web.Feed.CollaborationRequestsFeedSource>();

        services.AddScoped<FlowOS.Web.Feed.SessionInterestFeedSource>();

        services.AddScoped<FlowOS.Web.Feed.StudentSessionInterestFeedSource>();

        services.AddScoped<FlowOS.Web.Feed.LeasedHallsFeedSource>();

        services.AddScoped<FlowOS.Web.Feed.TrustLedgerFeedSource>();

        services.AddScoped<FlowOS.Web.Feed.SlotsFeedSource>();

        services.AddScoped<FlowOS.Web.Feed.IActiveFeedStore, FlowOS.Web.Feed.DefaultActiveFeedStore>();

        // #13874 — the same loaders for the native shell, which has no circuit.
        services.AddScoped<FlowOS.Web.Feed.IMyCalendarClient, FlowOS.Web.Feed.MyCalendarClient>();

        // #6172 — the header search; owns a child scope per call, so it never shares the circuit's DbContexts.
        services.AddScoped<FlowOS.Web.Feed.CrossFeedSearch>();

        services.AddSingleton<FlowOS.Web.Feed.IFeedAssistProvider, FlowOS.Web.Feed.RoleBasedFeedAssistProvider>();

        services.AddScoped<FlowOS.Web.Feed.DiscoveryFeedSource>();

        services.AddScoped<FlowOS.Web.Feed.PractitionerDiscoveryFeedSource>();

        services.AddScoped<FlowOS.Web.Feed.FollowedPeopleFeedSource>();

        services.AddScoped<FlowOS.Web.Feed.FollowedStudiosFeedSource>();

        services.AddScoped<FlowOS.Web.Feed.FollowedActorsIntentFeedSource>();

        return services;
    }
}
