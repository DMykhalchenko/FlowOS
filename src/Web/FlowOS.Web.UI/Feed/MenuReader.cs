// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Access;
using FlowOS.Web.Account;
using FlowOS.Web.Admin;
using FlowOS.Web.Components;
using FlowOS.Web.Localization;
using FlowOS.Web.Observability;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using FlowOS.Web.Relationships;
using FlowOS.Web.Settings;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Feed;

// The places of «Меню» read on the server, for the sheet of the web and for the app's over the first-party API (#13900): the roles come from the claims, what the person has from the readers that own it.
public sealed class MenuReader(
    IActiveFeedStore feeds,
    ActiveFacetRoles facets,
    ISpaceAccessClient access,
    IReleaseFlagGate flags,
    IPractitionerClient practitioners,
    IStudioSettingsClient settingsClient,
    ShellSpaceNameState spaceNames,
    IMenuFactsReader factsReader,
    IStudentProfileChecklistClient studentChecklist,
    ITeacherVisibilityClient teacherVisibility,
    IAccountIdentityReader identities,
    IStringLocalizer<SharedResource> shared,
    IStringLocalizer<PublicResource> localizer,
    ILogger<MenuReader> logger) : IMenuReader
{
    public async Task<PersonMenu> ReadAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var actor = user.FindFirst(FlowClaimTypes.PlatformActorId)?.Value;
        if (actor is null || !Guid.TryParse(actor, out var actorGuid))
            return PersonMenu.Empty;

        var actorId = new PlatformActorId(actorGuid);

        var tenant = user.FindFirst(FlowClaimTypes.TenantIdSnakeCase)?.Value;
        TenantId? tenantId = tenant is not null && Guid.TryParse(tenant, out var tenantGuid)
            ? new TenantId(tenantGuid)
            : null;

        using var timings = new StepTimings(source: MenuTelemetry.Source, name: "launcher.load");
        var roles = await facets.DefaultViewRolesAsync(user);
        timings.Lap("roles");
        var groups = await feeds.GetGroupsAsync(actorId, tenantId, roles);
        timings.Lap("groups");

        // #8033 — «Знайти зал» follows the practitioner PROFILE, not the active Teacher role (owner, #7361 2026-10-18): the same thing the server
        // checks (hall_search.practitioner_required). The profile is read for the menu's person card and counters as well.
        var findHallOn = flags.IsEnabled(ReleaseFlags.LeasingFindHall);
        var profile = await practitioners.GetOwnProfileAsync(actorId, cancellationToken);
        timings.Lap("profile");
        var canFindHall = findHallOn && profile is not null;

        // §6a-group's own badge law — the same map the Стрічка ring reads (#6138, #6257): per cell, the reader's unread notifications whose card opens it.
        // «Актуальне» is a dock key, not a row (#6944), so it is not asked for.
        var counts = await feeds.GetRingCountsAsync(actorId, tenantId, [.. groups.Where(g => g.Id != FeedGroupPolicy.ActualId).Select(g => g.Id)]);
        timings.Lap("counts");

        // The space card is the person's own space (#8521): it reaches them whichever hat they wear, so it asks membership (HoldsAsync), not the active facet.
        var ownsSpace = tenantId is not null && await facets.HoldsAsync(user, AppFacet.Host);
        // #12009 — the place «Викладання» is the person's who HOLDS the teacher role, the same test `/settings?place=teach` (SettingsPage) and every `/practitioner/*`
        // page of the place (the Practitioner policy) ask: a practitioner profile without the role drew a place whose rows and «Налаштування» could not open.
        var holdsTeacher = await facets.HoldsAsync(user, AppFacet.Teacher);
        timings.Lap("holds");
        var facts = await ReadFactsAsync(actorId, ownsSpace ? tenantId : null, holdsTeacher, cancellationToken);
        timings.Lap("facts");
        var menu = await BuildMenuAsync(groups, counts, actorId, tenantId, holdsTeacher, ownsSpace, canFindHall, facts.RentalRequests, facts.RentDue, timings, cancellationToken);
        menu = menu with { Facts = facts, AsksForTeachers = flags.IsEnabled(ReleaseFlags.RelationshipsSeek) };
        // The teacher's counter is the profile's checklist, so it needs the profile as well as the role.
        menu = await WithProfileCountsAsync(menu, user, actorId, teaches: holdsTeacher && profile?.Slug is not null, ownsSpace ? tenantId : null, cancellationToken);
        timings.Lap("profile");

        // #12190 — the address under the name is a CONFIRMED one only, never the e-mail claim (it may be an address never confirmed).
        var confirmedEmail = (await identities.ReadAsync(actorId, cancellationToken))?.ConfirmedEmail;
        menu = menu with
        {
            Person = new(string.IsNullOrWhiteSpace(profile?.Location) ? null : profile.Location, confirmedEmail, holdsTeacher && profile?.Slug is not null ? FacetRoutes.Profile(AppFacet.Teacher) : null),
        };

        // #9384 — one line per read: where the time went, step by step (the slowest named), so a slow menu is read off the log, not guessed.
        logger.LogInformation("Launcher sheet load took {TotalMs:0} ms, slowest {Slowest}: {Steps}", timings.TotalMs, timings.Slowest, timings.Format());
        return menu;
    }

    // The groups of each place from what the person HAS (coverage table, `docs/ui/redesign/menu-places-coverage.md`): a row only for a page the person holds, a count only on an action (D52-N7).
    // #10763 — the facts are the optional half of the menu (today's class, the next one, plans, rent): the places themselves do not need them, so a failed read
    // is logged and the menu is drawn without them, not as a failed menu. Their absence reads as «nothing to say», never as an error the person must act on.
    private async Task<MenuFacts> ReadFactsAsync(PlatformActorId actorId, TenantId? spaceTenant, bool teaches, CancellationToken cancellationToken)
    {
        try
        {
            return await factsReader.ReadAsync(actorId, spaceTenant, teaches, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Reading the menu facts failed");
            return MenuFacts.Empty;
        }
    }

    // One read per role the person holds, one after another (each client reads in its own scope, ADR-0014). A failed read is logged and the counter is not drawn:
    // the checklist is a reminder, never a reason the menu fails.
    private async Task<PersonMenu> WithProfileCountsAsync(PersonMenu menu, ClaimsPrincipal user, PlatformActorId actorId, bool teaches, TenantId? spaceTenant, CancellationToken cancellationToken)
    {
        try
        {
            var learn = await studentChecklist.GetAsync(user, actorId, cancellationToken);
            var teach = teaches ? (await teacherVisibility.GetAsync(actorId, cancellationToken))?.Checklist : null;
            var space = spaceTenant is { } tid ? await settingsClient.GetVisibilityChecklistAsync(tid, cancellationToken) : null;
            return menu with
            {
                LearnProfile = learn is null ? null : new(learn.DoneCount, learn.Total),
                TeachProfile = teach is null ? null : new(teach.DoneCount, teach.Total),
                SpaceProfile = space is null ? null : new(space.DoneCount, space.Total),
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Reading the profile counts of the menu failed");
            return menu;
        }
    }

    private async Task<PersonMenu> BuildMenuAsync(IReadOnlyList<FeedGroup> groups, IReadOnlyDictionary<string, int?> counts, PlatformActorId actorId, TenantId? tenantId, bool holdsTeacher, bool ownsSpace, bool canFindHall, int rentalRequests, int rentDue, StepTimings timings, CancellationToken cancellationToken)
    {
        // D52-N17 (#10622): the three entries that left the settings tree lead to their own pages; every other id stays a settings category.
        static string Setting(string id) => SettingsDeepLinks.OwnPageFor(id) ?? $"{FacetRoutes.Settings}?active={id}";
        static IReadOnlyList<MenuRow> Of(params MenuRow?[] rows) => [.. rows.OfType<MenuRow>()];

        static MenuTile Tile(string key, string title, string sub, string icon, IReadOnlyList<MenuRow> rows) => new(key, title, sub, icon, rows);
        static IReadOnlyList<MenuTile> Tiles(params MenuTile[] tiles) => [.. tiles.Where(t => t.Rows.Count > 0)];   // no tile with nothing behind it
        var rewards = flags.IsEnabled(ReleaseFlags.GamificationOwnerRules);

        // The line names only what the tile holds.
        string StudentsSub(bool hasNew, bool hasRewards) => shared[(hasNew, hasRewards) switch
        {
            (true, true) => "Menu.D.Sub.StudentsRewards",
            (true, false) => "Menu.D.Sub.Students",
            (false, true) => "Menu.D.Sub.Rewards",
            _ => "Menu.D.Sub.StudentList",
        }].Value;

        // A row of a feed cell: held cells only, named as the feed names them; `counted` only for the two actions the boards count.
        MenuRow? Held(IReadOnlyList<FeedGroup> from, IReadOnlyDictionary<string, int?> numbers, string id, bool counted = false, string? href = null) =>
            from.FirstOrDefault(g => g.Id == id) is { } g ? new(localizer[g.LabelKey].Value, href ?? Group(id), counted ? numbers.GetValueOrDefault(id) : null) : null;

        MenuSpace? space = null;
        if (tenantId is { } tenant && ownsSpace)
        {
            // The space's cells are the studio's own, which a person's ring may not hold, so they are read as the Host ring.
            var host = groups;
            var hostCounts = counts;
            if (!groups.Any(g => g.Id == FeedGroupPolicy.StudioId))
            {
                host = await feeds.GetGroupsAsync(actorId, tenant, [FlowOSRoles.Student, FlowOSRoles.Host]);
                timings.Lap("space-groups");
                hostCounts = await feeds.GetRingCountsAsync(actorId, tenant, [.. host.Select(g => g.Id)]);
                timings.Lap("space-counts");
            }
            var mark = await spaceNames.GetAsync(tenant, async t => (await settingsClient.GetAsync(t, cancellationToken)) is { } settings ? new SpaceMark(settings.Name, settings.LogoRef) : null);
            timings.Lap("space-name");
            var studioHeld = host.Any(g => g.Id == FeedGroupPolicy.StudioId);
            var spaceAll = new MenuAll(
                Of(studioHeld ? new MenuRow(shared["Menu.Schedule"].Value, $"{Group(FeedGroupPolicy.StudioId)}&view={FeedGroupPolicy.ViewAll}") : null),
                Of(
                    studioHeld ? new(shared["Rail.Overview"].Value, "/admin/analytics") : null,   // the page of the boards Overview*, not the schedule cell (#7468)
                    new(shared["Menu.D.ScheduleImport"].Value, "/admin/schedule/import")),
                Tiles(
                    Tile("students", shared["Rail.Students"].Value, StudentsSub(host.Any(g => g.Id == FeedGroupPolicy.NewStudentsId), rewards), "clients", Of(
                        Held(host, hostCounts, FeedGroupPolicy.ClientsId) is { } clients ? clients with { Label = shared["Rail.Students"].Value } : null,
                        Held(host, hostCounts, FeedGroupPolicy.NewStudentsId),
                        rewards ? new(shared["Menu.D.Rewards"].Value, "/admin/gamification") : null)),   // «Нагороди» (D52-X45, #6274)
                                                                                                         // «Ведучі» — the page of the boards Leaders* (InstructorsSettingsBody), where «+ Запросити викладача» (#9352) and «Запити від викладачів» (#9444) live
                    Tile("leaders", localizer["Settings.List.Facilitators"].Value, shared["Menu.D.Sub.Leaders"].Value, "profile", Of(new MenuRow(localizer["Settings.List.Facilitators"].Value, SettingsDeepLinks.LeadersRoute))),
                    Tile("requests", shared["Menu.D.TileRequests"].Value, shared["Menu.D.Sub.Requests"].Value, "mail", Of(
                        Held(host, hostCounts, FeedGroupPolicy.HostLeasesId) is { } leases ? leases with { Label = shared["Menu.D.RentRequests"].Value, Href = RentRequestsHref(rentalRequests), Count = rentalRequests } : null,
                        Held(host, hostCounts, FeedGroupPolicy.WaitlistId),
                        new(shared["Menu.D.Demand"].Value, "/admin/demand"))),
                    Tile("money", shared["Menu.D.GroupMoney"].Value, shared["Menu.D.Sub.Money"].Value, "card", Of(
                        Held(host, hostCounts, FeedGroupPolicy.PaymentsId, counted: true),
                        Held(host, hostCounts, FeedGroupPolicy.MembershipsId),
                        Held(host, hostCounts, FeedGroupPolicy.MembershipPlansId),
                        Held(host, hostCounts, FeedGroupPolicy.OrdersId),
                        new(shared["Menu.D.Checkout"].Value, "/me/feed?group=payments&paylink=true"))),
                    Tile("content", shared["Menu.D.GroupContent"].Value, shared["Menu.D.Sub.SpaceContent"].Value, "content", Of(
                        new(shared["Rail.Shop"].Value, "/admin/shop/products"),   // «Магазин» is its own page, not a settings category (owner 04.11)
                        new(shared["Menu.PagesTile"].Value, Setting(SettingsTree.SpacePages)),
                        new(shared["Menu.D.PlansFull"].Value, Setting(SettingsTree.SpaceLearningPaths)))),
                    Tile("premises", shared["Menu.PremisesTile"].Value, shared["Menu.D.Sub.Premises"].Value, "building", Of(
                        studioHeld ? new MenuRow(shared["Menu.PremisesTile"].Value, $"{Group(FeedGroupPolicy.StudioId)}&view={FeedGroupPolicy.ViewHalls}") : null))));
            space = new(
                mark?.Name ?? shared["Menu.Spaces"].Value,
                string.IsNullOrEmpty(mark?.LogoRef) ? null : mark.LogoRef,
                spaceAll,
                hostCounts.GetValueOrDefault(FeedGroupPolicy.PaymentsId) ?? 0,
                !(await access.GetAsync(tenant, actorId, cancellationToken)).ViewerIsOwner);
        }

        // «Викладання»: a person who holds the teacher role (#12009). A teacher's own «Публічний фід» and «Тариф» are for one with no space (a host's plan is the space's, in its own group).
        MenuAll? teaching = null;
        if (holdsTeacher)
        {
            teaching = new MenuAll(
                [],
                Of(new MenuRow(shared["Rail.Overview"].Value, "/practitioner/overview"), new MenuRow(shared["Menu.D.MySchedule"].Value, "/practitioner/schedule")),
                Tiles(
                    Tile("students", shared["Menu.MyStudents"].Value, shared["Menu.D.Sub.MyStudents"].Value, "clients", Of(new MenuRow(shared["Menu.MyStudents"].Value, "/practitioner/students"))),
                    Tile("collaborations", shared["Menu.D.TileCollaboration"].Value, shared["Menu.D.Sub.Collaboration"].Value, "studio-collaboration", Of(new MenuRow(shared["Menu.D.Collaborations"].Value, "/practitioner/collaborations"))),
                    Tile("halls", shared["Menu.D.GroupHalls"].Value, shared["Menu.D.Sub.Halls"].Value, "building", Of(
                        new(shared["Menu.PremisesTile"].Value, "/practitioner/venues"),
                        canFindHall ? new(shared["Nav.FindHall"].Value, LauncherAccountTiles.FindHallHref) : null,
                        new(shared["Menu.D.FindSpace"].Value, "/practitioner/find-space"),
                        new(shared["Menu.D.Rent"].Value, $"{Group(FeedGroupPolicy.StudioRelationsId)}&view={FeedGroupPolicy.ViewLeases}", rentDue))),
                    Tile("payouts", shared["Menu.D.TilePayouts"].Value, shared["Menu.D.Sub.Payouts"].Value, "card", Of(
                        new(shared["Menu.D.TilePayouts"].Value, "/me/feed?group=payments"),
                        // «Мої абонементи» (#12666, DEC-417): for a teacher with no space, behind the teacher-sales flag
                        space is null && flags.IsEnabled(ReleaseFlags.MembershipsTeacherSales) ? new(shared["Menu.D.MyMemberships"].Value, "/practitioner/packages") : null)),
                    Tile("content", shared["Menu.D.GroupContent"].Value, shared["Menu.D.Sub.TeachContent"].Value, "content", Of(
                        new(shared["Menu.PagesTile"].Value, Setting(SettingsTree.Pages)),
                        new(shared["Menu.D.PlansFull"].Value, Setting(SettingsTree.LearningPaths)))),
                    // «Попит поруч» (D52-X63e), dark behind the seek flag
                    Tile("demand", shared["Menu.D.DemandNearby"].Value, shared["Menu.D.Sub.Demand"].Value, "location-pin", Of(
                        flags.IsEnabled(ReleaseFlags.RelationshipsSeek) ? new MenuRow(shared["Menu.D.DemandNearby"].Value, SeekRoutes.TeacherDemandPath) : null))));
        }

        return new(space, teaching, holdsTeacher, MenuFacts.Empty);
    }

    private static string Group(string id) => $"/me/feed?group={id}";

    // #11641 — «Запити на оренду» with requests waiting leads to them (the space's «Зали», where each has «Підтвердити»); with none, to the space's leases as before.
    private static string RentRequestsHref(int waiting) =>
        waiting > 0 ? $"{Group(FeedGroupPolicy.StudioId)}&view={FeedGroupPolicy.ViewHalls}" : Group(FeedGroupPolicy.HostLeasesId);
}
