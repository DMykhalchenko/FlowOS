// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Reflection;
using FlowOS.App.Auth;
using FlowOS.App.PlatformServices;
using FlowOS.ClientHttp;
using FlowOS.BuildingBlocks.Application.LiveSignals;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Web.Booking;
using FlowOS.Web.Components;
using FlowOS.Web.Conversations;
using FlowOS.Web.PlatformServices;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Shell;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FlowOS.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts => fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular"));

        builder.Services.AddMauiBlazorWebView();
        builder.Services.AddAuthorizationCore();
        builder.Services.AddSingleton<ExternalAuthStateProvider>();
        builder.Services.AddSingleton<AuthenticationStateProvider>(sp => sp.GetRequiredService<ExternalAuthStateProvider>());

        // The platform seams of the UI library (net11 3.5): what the web gets from the request, the cookie and the document, the shell gets from the device.
        builder.Services.AddSingleton(TimeProvider.System);
        // The library's strings (its resources sit under Resources/, as in the host) and the studio's clock the class rows are drawn by.
        builder.Services.AddLocalization(options => options.ResourcesPath = "Resources");
        builder.Services.AddSingleton<StudioTime>();
        builder.Services.AddSingleton<IShellKeyValueStore, PreferencesKeyValueStore>();
        builder.Services.AddSingleton<ShellCookieJar>();
        builder.Services.AddSingleton<ShellRequestContext>();
        builder.Services.AddSingleton<IRequestContext>(sp => sp.GetRequiredService<ShellRequestContext>());
        builder.Services.AddSingleton<IClientStorage>(sp => sp.GetRequiredService<ShellRequestContext>());
        builder.Services.AddSingleton<ShellThemeChoice>();
        builder.Services.AddSingleton<IThemePreference, ShellThemePreference>();
        builder.Services.AddSingleton<ShellCulture>();
        builder.Services.AddSingleton<ICultureSource, ShellCultureSource>();
        builder.Services.AddSingleton<ILanguageSwitch, ShellLanguageSwitch>();
        builder.Services.AddSingleton<ShellReleaseFlagGate>();
        builder.Services.AddSingleton<IReleaseFlagGate>(sp => sp.GetRequiredService<ShellReleaseFlagGate>());

        // What an open sheet tells the shell: its keys and what is said aloud after an action (scoped: the navigation they read belongs to the web view).
        builder.Services.AddScoped<ShellDockState>();
        builder.Services.AddScoped<SheetHostState>();
        builder.Services.AddScoped<ShellNotices>();
        builder.Services.AddSingleton<FlowOS.Web.Components.Shared.Nebula.FlowAvatarNebulaCache>();
        // The help (#14041): read from the site, and then it answers as the site's own catalogue does, the pictures and the one question about the class catalogue included.
        builder.Services.AddSingleton<FlowOS.Web.Help.IHelpLibraryClient>(sp => new HttpHelpLibraryClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton(sp => new FlowOS.Web.Help.ReadHelpCatalogue(
            sp.GetRequiredService<FlowOS.Web.Help.IHelpLibraryClient>(), sp.GetRequiredService<FirstPartyHttpOptions>().BaseAddress.GetLeftPart(UriPartial.Authority), sp.GetRequiredService<TimeProvider>()));
        builder.Services.AddSingleton<FlowOS.Web.Help.IHelpCatalogue>(sp => sp.GetRequiredService<FlowOS.Web.Help.ReadHelpCatalogue>());
        builder.Services.AddSingleton<FlowOS.Web.Help.IHelpShotCatalogue>(sp => sp.GetRequiredService<FlowOS.Web.Help.ReadHelpCatalogue>());
        builder.Services.AddSingleton<FlowOS.Web.ClassCatalogue.IClassCatalogueLinks>(sp => sp.GetRequiredService<FlowOS.Web.Help.ReadHelpCatalogue>());
        builder.Services.AddScoped<FlowOS.Web.Help.HelpSheetState>();
        builder.Services.AddSingleton<FlowOS.Web.Help.IHelpChoiceClient>(sp => new HttpHelpChoiceClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddScoped<FlowOS.Web.Help.HelpChoiceState>();
        // What the open screen hands to the «Дії» key of the dock.
        builder.Services.AddScoped<ShellActionsState>();
        builder.Services.AddSingleton<FlowOS.BuildingBlocks.Domain.Taxonomy.IDisciplineTaxonomyReader>(_ =>
        {
            using var taxonomy = typeof(MauiProgram).Assembly.GetManifestResourceStream("disciplines.json")!;
            return ShellDisciplines.Read(taxonomy);
        });
        builder.Services.AddSingleton<FlowOS.BuildingBlocks.Domain.Catalogue.ICatalogueReader>(_ =>
        {
            using var taxonomy = typeof(MauiProgram).Assembly.GetManifestResourceStream("disciplines.json")!;
            return ShellCatalogue.Read(taxonomy);
        });
        builder.Services.AddSingleton<FlowOS.BuildingBlocks.Domain.Catalogue.ICityReference>(_ =>
        {
            using var cities = typeof(MauiProgram).Assembly.GetManifestResourceStream("cities.json")!;
            return ShellCities.Read(cities);
        });

        // Sign-in and the pipeline of requests that carry the person's tokens (net11 3.6, ADR-0032). The base address and the client id are the defaults of FirstPartyHttpOptions.
        var http = new FirstPartyHttpOptions();
#if DEBUG
        if (typeof(MauiProgram).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "FlowOsShellHost")?.Value is { Length: > 0 } host)
            http.BaseAddress = new Uri(host);
#endif
        builder.Services.AddSingleton(http);
        builder.Services.AddSingleton<IShellSecretStore, SecureStorageSecretStore>();
        builder.Services.AddSingleton<IFirstPartyTokenStore, ShellTokenStore>();
        builder.Services.AddSingleton<IPendingSignInStore, ShellPendingSignInStore>();
        builder.Services.AddSingleton<ShellBrowser>();
        builder.Services.AddSingleton<IDeviceReturn>(sp => sp.GetRequiredService<ShellBrowser>());
        builder.Services.AddSingleton<IShellNetwork, DeviceNetwork>();
        builder.Services.AddSingleton<ShellConnection>();
        builder.Services.AddSingleton<ShellBack>();
        builder.Services.AddSingleton<ShellColumnBack>();
        builder.Services.AddSingleton<ISignInBrowser, SystemBrowserSignIn>();
        builder.Services.AddSingleton<IShellIdentity>(sp => sp.GetRequiredService<ExternalAuthStateProvider>());
        builder.Services.AddSingleton(sp => new FirstPartyDevice(
            ShellDeviceId.GetOrCreate(sp.GetRequiredService<IShellKeyValueStore>()), $"{DeviceInfo.Current.Manufacturer} {DeviceInfo.Current.Model}".Trim()));
        builder.Services.AddSingleton(sp => new AuthenticatedHttp(FirstPartyHttpPipeline.Create(
            sp.GetRequiredService<IFirstPartyTokenStore>(), sp.GetRequiredService<FirstPartyHttpOptions>(), sp.GetRequiredService<TimeProvider>(), new HttpClientHandler())));
        builder.Services.AddSingleton<IShellMe>(sp => new HttpShellMe(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton(sp =>
        {
            var options = sp.GetRequiredService<FirstPartyHttpOptions>();
            return new FirstPartySignIn(
                new HttpClient { BaseAddress = options.BaseAddress }, sp.GetRequiredService<IFirstPartyTokenStore>(), sp.GetRequiredService<IPendingSignInStore>(),
                sp.GetRequiredService<ISignInBrowser>(), Options.Create(options), sp.GetRequiredService<TimeProvider>());
        });
        // Push (net11 3.7, #11872): the session tells the registration who is signed in; the registration keeps the server's record of this device's token true.
        builder.Services.AddSingleton<IShellPushTokens>(sp => new HttpShellPushTokens(sp.GetRequiredService<AuthenticatedHttp>().Client));
#if ANDROID
        builder.Services.AddSingleton<IShellPushTokenSource, FcmPushTokenSource>();
        builder.Services.AddSingleton<IShellNotificationPermission, AndroidNotificationPermission>();
#else
        builder.Services.AddSingleton<IShellNotificationPermission, NoNotificationPermission>();
#endif
        builder.Services.AddSingleton<IDevicePush>(sp => sp.GetRequiredService<IShellNotificationPermission>());
        builder.Services.AddSingleton<IShellPush, ShellPushRegistration>();
        builder.Services.AddSingleton<ShellSession>();
        builder.Services.AddSingleton<IStudentBookingClient>(sp => new HttpStudentBookingClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<IBookedClassClient>(sp => new HttpBookedClassClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<FlowOS.Web.Scheduling.IDeviceCalendar, ShellCalendar>();
        builder.Services.AddSingleton<IOpenClassClient>(sp => new HttpOpenClassClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<IFamilyBookingClient>(sp => new HttpFamilyBookingClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<FlowOS.Web.Feed.INextClassClient>(sp => new HttpNextClassClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<IPersonFactsReader>(sp => new HttpPersonFactsReader(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<ShellPerson>();
        builder.Services.AddSingleton<FlowOS.Web.Settings.IMySettingsClient>(sp => new HttpMySettingsClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<FlowOS.Web.Settings.IMySecurityClient>(sp => new HttpMySecurityClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<FlowOS.Web.Privacy.IMyPrivacyClient>(sp => new HttpMyPrivacyClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<FlowOS.Web.WhatsNew.IMyWhatsNewClient>(sp => new HttpMyWhatsNewClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<FlowOS.Web.Payments.IStudentPaymentHistoryClient>(sp => new HttpStudentPaymentHistoryClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<FlowOS.Web.Payments.IStudentShopOrderClient>(sp => new HttpStudentShopOrderClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<FlowOS.Web.Notifications.IMyEventsClient>(sp => new HttpMyEventsClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<ShellNewEvents>();
        // «Повідомлення» (#13892): the library's page over the first-party API. A team chat and its settings are the web's, so the settings answer «none».
        builder.Services.AddSingleton<IConversationsClient>(sp => new HttpConversationsClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<ITeamChatClient>(sp => new HttpTeamChatClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<IUserTemplatesClient>(sp => new HttpUserTemplatesClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<ITeamChatSettingsClient, ShellTeamChatSettings>();
        builder.Services.AddSingleton<ShellUnreadMessages>();
        builder.Services.AddSingleton<ShellLiveSignals>();
        builder.Services.AddSingleton<ILiveSignals>(sp => sp.GetRequiredService<ShellLiveSignals>());
        builder.Services.AddScoped<FlowOS.Web.LiveSignals.CircuitLiveSignals>();
        builder.Services.AddScoped<FlowOS.Web.Notifications.NotificationReadSignal>();
        builder.Services.AddScoped<FlowOS.Web.Drafts.IDraftStore, FlowOS.Web.Drafts.DraftStore>();
        builder.Services.AddScoped<FlowOS.Web.Offline.IOfflineSnapshotStore, FlowOS.Web.Offline.OfflineSnapshotStore>();
        builder.Services.AddSingleton<FlowOS.Web.Notifications.IMyActionsClient>(sp => new HttpMyActionsClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<FlowOS.Web.Student.ITrustReflectionClient>(sp => new HttpTrustReflectionClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<FlowOS.Web.Feed.IMyCalendarClient>(sp => new HttpMyCalendarClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        // «Мої плани» (#13921): the list, the sheet's changes and the steps are one client.
        builder.Services.AddSingleton(sp => new HttpEnrollmentClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<FlowOS.Web.LearningPaths.IEnrollmentClient>(sp => sp.GetRequiredService<HttpEnrollmentClient>());
        builder.Services.AddSingleton<FlowOS.Web.LearningPaths.IPlanStepsReader>(sp => sp.GetRequiredService<HttpEnrollmentClient>());
        // «Мої запити» (#13932): the list and the form «Створити» are one client.
        builder.Services.AddSingleton(sp => new HttpMySeekRequestsClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<FlowOS.Web.Relationships.IMySeekRequestsClient>(sp => sp.GetRequiredService<HttpMySeekRequestsClient>());
        builder.Services.AddSingleton<FlowOS.Web.Relationships.ISeekRequestSender>(sp => sp.GetRequiredService<HttpMySeekRequestsClient>());
        // «Відгук про FlowOS» (#13942).
        builder.Services.AddSingleton(sp => new HttpFeedbackClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        // «Мої абонементи» (#13905): the library's page; a link it hands on is the site's, not the web view's.
        builder.Services.AddSingleton<FlowOS.Web.Memberships.IStudentMembershipsClient>(sp => new HttpStudentMembershipsClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<FlowOS.Web.Memberships.IPlanOfferClient>(sp => new HttpPlanOfferClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<FlowOS.Web.Memberships.ITeacherGiftOfferClient>(sp => new HttpTeacherGiftOfferClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<FlowOS.Web.Memberships.IGiftRedemptionClient>(sp => new HttpGiftRedemptionClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<FlowOS.Web.Memberships.IMembershipInviteClient>(sp => new HttpMembershipInviteClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<FlowOS.Web.Account.IInvitationClient>(sp => new HttpInvitationClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<FlowOS.Web.Presentation.IPublicOrigin>(new ShellPublicOrigin(http));
        // «Викладачі» (#13923): one client for the page and for the card and the sharing sheet of a teacher.
        builder.Services.AddSingleton<FlowOS.Web.Public.IDirectoryReader>(sp => new HttpDirectoryReader(sp.GetRequiredService<AuthenticatedHttp>().Client));
        // «Заняття» (#13990): the class catalogue of the site.
        builder.Services.AddSingleton<FlowOS.Web.ClassCatalogue.IClassCatalogueReader>(sp => new HttpClassCatalogueReader(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<FlowOS.Web.Public.ITeacherPageReader>(sp => new HttpTeacherPageReader(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<FlowOS.Web.Relationships.ISeekFormReader>(sp => new HttpSeekFormReader(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton(sp => new HttpSpaceShopClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<FlowOS.Web.Shop.ISpaceShopReader>(sp => sp.GetRequiredService<HttpSpaceShopClient>());
        builder.Services.AddSingleton<FlowOS.Web.Shop.IPublicShopOrderClient>(sp => sp.GetRequiredService<HttpSpaceShopClient>());
        // The page of a space and «Запит на заняття» over it (#14074) are one client.
        builder.Services.AddSingleton(sp => new HttpSpacePageReader(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<FlowOS.Web.Public.ISpacePageReader>(sp => sp.GetRequiredService<HttpSpacePageReader>());
        builder.Services.AddSingleton<FlowOS.Web.Scheduling.ISpaceRequestSender>(sp => sp.GetRequiredService<HttpSpacePageReader>());
        builder.Services.AddSingleton<FlowOS.Web.LearningPaths.ILearningPlanOffersClient>(sp => new HttpLearningPlanOffersClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<FlowOS.Web.Public.ISpaceClassesReader>(sp => new HttpSpaceClassesReader(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<FlowOS.Web.Public.IContentPageReader>(sp => new HttpContentPageReader(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton(sp => new HttpMyTeachersClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<FlowOS.Web.People.IMyTeachersClient>(sp => sp.GetRequiredService<HttpMyTeachersClient>());
        builder.Services.AddSingleton<FlowOS.Web.People.IMyTeachersPageReader>(sp => sp.GetRequiredService<HttpMyTeachersClient>());

        // «Дисципліни» (#13938).
        builder.Services.AddSingleton<FlowOS.Web.Student.IMyDisciplinesClient>(sp => new HttpMyDisciplinesClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        // «Меню» (#13900): its places and its search. What was read last is kept for the next opening, and the layout drops it when the person changes.
        builder.Services.AddSingleton(sp => new HttpMenuClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<FlowOS.Web.Feed.IMenuReader>(sp => sp.GetRequiredService<HttpMenuClient>());
        builder.Services.AddSingleton<FlowOS.Web.Feed.IMenuSearch>(sp => sp.GetRequiredService<HttpMenuClient>());
        builder.Services.AddScoped<LauncherMenuCache>();
        builder.Services.AddSingleton<IPublicScheduleClient>(sp => new HttpPublicScheduleClient(sp.GetRequiredService<AuthenticatedHttp>().Client));
        builder.Services.AddSingleton<IEventDetailClient>(sp => new HttpEventDetailClient(sp.GetRequiredService<AuthenticatedHttp>().Client));

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
#endif

        var app = builder.Build();
        app.Services.GetRequiredService<ShellCulture>().Start(CultureInfo.CurrentCulture);
        return app;
    }
}
