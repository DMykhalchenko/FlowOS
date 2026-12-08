// SPDX-License-Identifier: Apache-2.0
using System.Collections.Immutable;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Profile;
using FlowOS.Web.Relationships;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Notifications;

/// <summary>
/// D52-X63v (5) (#12375): one line of «Підсумок дня» for a teacher about a group of «Шукаю» requests that formed during the last day —
/// the same group «Попит поруч» shows them: their discipline, their city or online. Written only for a teacher whose digest is daily.
/// </summary>
internal sealed class DemandDigestLineWorker(
    WorkerHeartbeatContext heartbeat,
    IServiceScopeFactory scopeFactory,
    TimeProvider clock,
    ILogger<DemandDigestLineWorker> logger)
    : PeriodicWorker(heartbeat, logger)
{
    internal static readonly TimeSpan CycleInterval = TimeSpan.FromHours(1);
    private static readonly TimeSpan NewFor = TimeSpan.FromDays(1);

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        await RequestAsync(scope.ServiceProvider, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
    }

    internal static async Task RequestAsync(IServiceProvider sp, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!sp.GetRequiredService<IReleaseFlagGate>().IsEnabled(ReleaseFlags.RelationshipsSeek))
            return;

        var groups = await sp.GetRequiredService<IPublicDemandClient>().GetAsync(cancellationToken).ConfigureAwait(false);
        if (groups.Count == 0)
            return;

        var old = (await sp.GetRequiredService<GetPublicDemandHandler>().HandleAsync(now - NewFor, cancellationToken).ConfigureAwait(false))
            .Select(KeyOf)
            .ToHashSet(StringComparer.Ordinal);

        var profiles = sp.GetRequiredService<IPractitionerProfileRepository>();
        var digests = sp.GetRequiredService<IDigestPreferenceRepository>();
        var cities = sp.GetRequiredService<ICityReference>();
        var request = sp.GetRequiredService<RequestNotificationHandler>();
        // DEC-139 — a teacher hidden everywhere is not told, as TeacherSeekReach does not ask them.
        var hidden = await sp.GetRequiredService<IPractitionerHiddenActors>().GetAsync(HidingLevels.Everywhere, cancellationToken).ConfigureAwait(false);

        foreach (var group in groups.Where(g => !old.Contains(KeyOf(g))))
        {
            var parameters = ParametersOf(group, sp, cities);
            var teachers = await profiles.GetByDisciplineAsync(group.Discipline, 0, int.MaxValue, cancellationToken).ConfigureAwait(false);

            // A group without a city is an online one and is near everybody. A draft, suspended or phone-addressed profile is not listed anywhere and is not told either.
            foreach (var teacher in teachers.Where(t => t.IsLinkable && !hidden.Hides(t.ActorId)).Where(t => group.City is null || (cities.TryResolveLocality(t.Location?.City, out var city) && city.Slug == group.City)))
            {
                var digest = await digests.FindAsync(teacher.ActorId, cancellationToken).ConfigureAwait(false);
                if (digest?.Cadence != DigestCadence.Daily)
                    continue;

                try
                {
                    // IsRequeue asks «was this ever requested», not «is one pending»: a teacher reads of a group once.
                    await request.HandleAsync(
                        new RequestNotificationCommand(
                            TenantId.Platform,
                            NotificationChannel.Email,
                            DemandNotificationTemplateKeys.NewGroupNearby,
                            RecipientRef.ForActor(teacher.ActorId.Value).ToString(),
                            KeyOf(group),
                            parameters,
                            IsRequeue: true),
                        cancellationToken).ConfigureAwait(false);
                }
                catch (InvalidOperationException ex) when (ex.Message is DomainErrorCodes.Notification.DuplicateRequest or DomainErrorCodes.Notification.ChannelNotConfigured)
                {
                    // Already told, or the teacher switched this letter off.
                }
                catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
                {
                    // One teacher's refusal does not deny the next their line, and a refusal said once is said again: logged, not retried.
                    sp.GetRequiredService<ILogger<DemandDigestLineWorker>>()
                        .LogWarning("Domain refused the demand digest line {Key}: {Code}", KeyOf(group), ex.Message);
                }
            }
        }
    }

    private static string KeyOf(PublicDemandGroup group) => $"demand:{group.Discipline}:{group.Format}:{group.City}";

    private static ImmutableDictionary<string, string> ParametersOf(PublicDemandGroup group, IServiceProvider sp, ICityReference cities)
    {
        using var culture = NotificationCulture.Render();
        var texts = sp.GetRequiredService<IStringLocalizer<PublicResource>>();
        var taxonomy = sp.GetRequiredService<IDisciplineTaxonomyReader>().GetAll();

        var place = texts[$"Demand.Format.{group.Format}"].Value;
        if (group.City is { } slug && cities.TryGetBySlug(slug, out var city))
            place = group.District is { } name && city.TryGetDistrict(name, out var district) ? district.NameUk : city.NameUk;

        return ImmutableDictionary<string, string>.Empty
            .Add("Discipline", DisciplineDisplayName.Resolve(group.Discipline, taxonomy))
            .Add("Part", texts[$"Seek.Part.{group.Part}"].Value)
            .Add("Place", place)
            .Add("People", ProfileMetaFormatter.Plural(texts, "Demand.People", group.People))
            .Add(NotificationParameterKeys.TargetRoute, SeekRoutes.TeacherDemandPath);
    }
}
