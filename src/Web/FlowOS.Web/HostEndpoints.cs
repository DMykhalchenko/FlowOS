// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.FirstParty;
using FlowOS.Web.Privacy;
using FlowOS.Web.Media;
using FlowOS.Web.GDPR;
using FlowOS.Web.Admin;
using FlowOS.Web.Booking;
using FlowOS.Web.Geo;
using FlowOS.Web.Public;
using FlowOS.Web.CRM;
using FlowOS.Web.Memberships;
using FlowOS.Web.Gamification;
using FlowOS.Web.Shop;
using FlowOS.Web.Payments;
using FlowOS.Web.Platform;
using FlowOS.Web.Notifications;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Localization;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Observability;
using FlowOS.Web.Telegram;
using FlowOS.Web.Messenger;
using FlowOS.Web.Integrations;
using FlowOS.Web.Account;
using FlowOS.Web.SEO;
using FlowOS.Web.SEO.SocialCards;

namespace FlowOS.Web;

// net11 task 1.5 (#11829): the route table of the host, in the order Program.cs used to list it. Each method is one area an RCL host can pick on its own;
// MapFlowOsEndpoints is the whole table. Program.cs maps no route itself (ProgramCsMapsNoRouteGuardTests).
public static class HostEndpoints
{
    public static WebApplication MapFlowOsSignInEndpoints(this WebApplication app)
    {
        app.MapAccountEndpoints();
        app.MapVerificationStandEndpoints();
        FlowOS.Web.Embed.BookingDoorEndpoints.MapBookingDoorEndpoints(app);
        app.MapPasskeyEndpoints();
        app.MapPhoneOtpEndpoints();
        app.MapTelegramSignIn();
        app.MapTelegramOidcCallback();
        return app;
    }

    public static WebApplication MapFlowOsPublicSurfaceEndpoints(this WebApplication app)
    {
        app.MapMetaDataDeletionEndpoints();
        app.MapMetaDeauthorizeEndpoints();
        app.MapConversionEndpoints();
        app.MapPublicApiEndpoints();
        app.MapFirstPartyAuthEndpoints();
        app.MapAssetLinks();
        app.MapFirstPartyApiEndpoints();
        app.MapConsentEndpoints();
        app.MapFeedbackEndpoints();
        app.MapInvitationEndpoints();
        app.MapBookingReturnEndpoints();
        app.MapCultureEndpoints();
        app.MapUiPreferenceEndpoints();
        return app;
    }

    public static WebApplication MapFlowOsTenantAdminEndpoints(this WebApplication app)
    {
        app.MapTenantIntegrationAdminEndpoints();
        app.MapIntegrationsGoogleConnectEndpoints();
        app.MapIntegrationsGoogleBusinessConnectEndpoints();
        app.MapTenantAdminEndpoints();
        app.MapPlaceCharacteristicsEndpoints();
        app.MapGeoSuggestionEndpoints();
        app.MapNearbyStudiosEndpoints();
        return app;
    }

    public static WebApplication MapFlowOsBookingEndpoints(this WebApplication app)
    {
        app.MapScheduleEndpoints();
        app.MapPushEndpoints();
        app.MapBookingEndpoints();
        app.MapPublicBookingEndpoints();
        app.MapPublicBookingPhoneOtpEndpoints();
        app.MapPublicBookingGuestRegisterEndpoints();
        app.MapMarketingConsentWithdrawalEndpoints();
        app.MapPublicVenuelessGuestRegisterEndpoints();
        FlowOS.Web.Integrations.AdRefusalEndpoints.MapAdRefusalEndpoints(app);
        app.MapVenuelessBookingEndpoints();
        app.MapClientEndpoints();
        // #5787 — GET /attendance/{bookingId} (AttendanceEndpoints.cs) removed: AttendanceRecord.Create lost
        // its last production caller in #5767, so the endpoint could only ever answer NotFound. Confirmed
        // unused across the whole repo — see AttendanceAdminClient.GetByBookingAsync's own removal.
        return app;
    }

    public static WebApplication MapFlowOsPaymentsEndpoints(this WebApplication app)
    {
        app.MapNotificationEndpoints();
        app.MapMembershipEndpoints();
        app.MapPaymentEndpoints();
        FlowOS.Web.Payments.PaymentReceiptEndpoints.MapPaymentReceiptEndpoints(app);
        app.MapPlatformBillingEndpoints();
        // Gamification (achievements + points/leaderboard/rewards) is free for every studio (#6960): it was a Pro
        // capability under #3182 until the owner lifted the gate. Each endpoint carries its own authorization.
        app.MapGamificationPointsEndpoints();
        app.MapShopEndpoints();
        app.MapGdprEndpoints();
        app.MapDataExportDownloadEndpoints();
        return app;
    }

    public static WebApplication MapFlowOsPractitionerEndpoints(this WebApplication app)
    {
        app.MapPractitionerEndpoints();
        app.MapPractitionerDiscoveryEndpoints();
        app.MapPlatformMediaOrphanEndpoints();
        app.MapTrustLedgerEndpoints();
        app.MapExportSignatureVerificationEndpoints();
        app.MapCollaborationEndpoints();
        app.MapPractitionerScheduleEndpoints();
        app.MapPractitionerGoogleCalendarConnectEndpoints();
        app.MapZoomConnectEndpoints();
        app.MapZoomWebhookEndpoints();
        return app;
    }

    public static WebApplication MapFlowOsSeoEndpoints(this WebApplication app)
    {
        app.MapSitemapEndpoints();
        app.MapIcalFeedEndpoints();
        app.MapIcalSlotEndpoints();
        FlowOS.Web.Presentation.QrEndpoints.MapQrEndpoints(app);
        app.MapRobotsTxtEndpoint();
        app.MapSocialCardEndpoints();
        app.MapLlmsTxtEndpoint();
        FlowOS.Web.ClassCatalogue.ClassCatalogueEndpoints.MapClassCatalogueEndpoints(app);
        FlowOS.Web.SEO.IndexNow.IndexNowKeyEndpoints.MapIndexNowKeyEndpoint(app);
        return app;
    }

    public static WebApplication MapFlowOsMessagingEndpoints(this WebApplication app)
    {
        app.MapTelegramWebhookEndpoints();
        app.MapPlatformTelegramWebhookEndpoints();
        app.MapMessengerWebhookEndpoints();
        app.MapTelegramMiniAppEndpoints();
        app.MapTelegramMiniAppReadEndpoints();
        app.MapTelegramAdminEndpoints();
        app.MapMessengerPageConnectEndpoints();
        app.MapMetaBusinessConnectEndpoints();
        app.MapPractitionerInstagramConnectEndpoints();
        app.MapContentAdminEndpoints();
        app.MapPublicContentEndpoints();
        app.MapMediaEndpoints();
        return app;
    }

    public static WebApplication MapFlowOsHealthEndpoints(this WebApplication app)
    {
        app.MapHealthEndpoints();
        return app;
    }

    public static WebApplication MapFlowOsEndpoints(this WebApplication app)
    {
        return app
            .MapFlowOsSignInEndpoints()
            .MapFlowOsPublicSurfaceEndpoints()
            .MapFlowOsTenantAdminEndpoints()
            .MapFlowOsBookingEndpoints()
            .MapFlowOsPaymentsEndpoints()
            .MapFlowOsPractitionerEndpoints()
            .MapFlowOsSeoEndpoints()
            .MapFlowOsMessagingEndpoints()
            .MapFlowOsHealthEndpoints();
    }
}
