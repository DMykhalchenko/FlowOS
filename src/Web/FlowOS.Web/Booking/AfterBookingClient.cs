// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Account;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications;
using FlowOS.Web.Student;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Booking;

// ADR-0014: the class is read in a child scope of its own; the other reads go through clients that open theirs.
internal sealed class AfterBookingClient(
    IServiceScopeFactory scopeFactory,
    IReleaseFlagGate flags,
    ICatalogueReader catalogue,
    IStudentClient students,
    IStudentBookingClient bookings,
    IFollowClient follows,
    IHiddenBannerClient prompts,
    IAccountIdentityReader identities,
    IStringLocalizer<SharedResource> shared,
    ILogger<AfterBookingClient> logger) : IAfterBookingClient
{
    private static readonly string Confirmed = BookingStatus.Confirmed.ToString();

    public async Task<IReadOnlyList<AfterBookingRow>> GetMissingAsync(PlatformActorId actorId, Guid slotId, CancellationToken cancellationToken)
    {
        if (!flags.IsEnabled(ReleaseFlags.BookingSaveForNextTime))
            return [];

        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var slots = services.GetRequiredService<IScheduleSlotRepository>();
        if (await slots.FindByIdAsync(new ScheduleSlotId(slotId), cancellationToken).ConfigureAwait(false) is not { } slot)
            return [];

        var teacher = await TeacherOfAsync(services, slot, cancellationToken).ConfigureAwait(false);
        // A renter's class stands in the hall's tenant, and the hall is not its space (D52-X109 (5)).
        var space = slot.Owner.Kind == SlotOwnerKind.Studio && slot.TenantId is { } tenantId
            && await services.GetRequiredService<ITenantRepository>().FindAsync(tenantId, cancellationToken).ConfigureAwait(false) is { } tenant
                ? (tenantId.Value, tenant.Name)
                : ((Guid, string)?)null;

        var (withTeacher, inSpace) = await BookedBeforeAsync(services, actorId, slotId, teacher?.Id, space?.Item1, cancellationToken).ConfigureAwait(false);
        var profile = await students.GetOwnProfileAsync(actorId, cancellationToken).ConfigureAwait(false);
        var asked = (await prompts.GetAsync(actorId, cancellationToken).ConfigureAwait(false))
            .Select(p => RowKindOf(p.Kind) is { } kind ? (kind, p.SlotId) : ((AfterBookingRowKind, Guid)?)null)
            .OfType<(AfterBookingRowKind, Guid)>()
            .ToHashSet();

        return AfterBookingRules.Missing(new AfterBookingFacts(
            actorId.Value,
            slot.IsConfidential,
            slot.Owner.Kind == SlotOwnerKind.Practitioner && slot.Owner.Id == actorId.Value,
            DisciplinesOf(slot),
            profile?.DisciplinePreferences ?? [],
            teacher,
            withTeacher,
            teacher is { } t && await follows.IsFollowingActorAsync(actorId, new PlatformActorId(t.Id), cancellationToken).ConfigureAwait(false),
            space,
            inSpace,
            space is { } s && await follows.IsFollowingStudioAsync(actorId, new BuildingBlocks.Domain.Tenancy.TenantId(s.Item1), cancellationToken).ConfigureAwait(false),
            asked));
    }

    public async Task RememberAskedAsync(PlatformActorId actorId, IReadOnlyList<AfterBookingRow> rows, CancellationToken cancellationToken)
    {
        foreach (var row in rows)
            await prompts.HideAsync(actorId, PromptKindOf(row.Kind), row.Id, null, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<AfterBookingRow>> SaveAsync(PlatformActorId actorId, IReadOnlyList<AfterBookingRow> rows, CancellationToken cancellationToken)
    {
        var failed = new List<AfterBookingRow>();

        var disciplines = rows.Where(r => r.Kind == AfterBookingRowKind.Discipline).ToList();
        if (disciplines.Count > 0 && !await TrySaveAsync(() => StudyAsync(actorId, disciplines, cancellationToken)).ConfigureAwait(false))
            failed.AddRange(disciplines);

        foreach (var row in rows.Where(r => r.Kind == AfterBookingRowKind.Teacher))
        {
            if (!await TrySaveAsync(() => follows.SetFollowingActorAsync(actorId, new PlatformActorId(row.Id), true, cancellationToken)).ConfigureAwait(false))
                failed.Add(row);
        }

        foreach (var row in rows.Where(r => r.Kind == AfterBookingRowKind.Space))
        {
            if (!await TrySaveAsync(() => follows.SetFollowingStudioAsync(actorId, new BuildingBlocks.Domain.Tenancy.TenantId(row.Id), true, cancellationToken)).ConfigureAwait(false))
                failed.Add(row);
        }

        return failed;
    }

    // The profile's list is replaced whole, so what is studied already is read and kept.
    private async Task StudyAsync(PlatformActorId actorId, IReadOnlyList<AfterBookingRow> rows, CancellationToken cancellationToken)
    {
        var profile = await students.GetOwnProfileAsync(actorId, cancellationToken).ConfigureAwait(false);
        var studied = profile?.DisciplinePreferences.ToList() ?? [];
        var added = rows.Select(r => r.Key).Where(k => !studied.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList();
        if (added.Count == 0)
            return;

        var identity = await identities.ReadAsync(actorId, cancellationToken).ConfigureAwait(false);
        // The first write makes the profile, and a profile refuses an empty name (the same fallback as the settings board).
        var name = identity?.DisplayName is { } given && !string.IsNullOrWhiteSpace(given) ? given : shared["Facet.Student"].Value;
        await students.SetDisciplinePreferencesAsync(actorId, name, [.. studied, .. added], cancellationToken).ConfigureAwait(false);
    }

    // One row that cannot be saved does not take the others with it; the person is told which one it was.
    private async Task<bool> TrySaveAsync(Func<Task> save)
    {
        try
        {
            await save().ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "A row of the question after a booking was not saved.");
            return false;
        }
    }

    private List<(string Key, string Name)> DisciplinesOf(ScheduleSlot slot)
    {
        var uk = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "uk";
        return [.. new[] { slot.Discipline }.Concat(slot.Parts.Select(p => p.Discipline))
            .Where(d => !string.IsNullOrWhiteSpace(d))
            .Select(d => catalogue.TryGet(CatalogueKind.Discipline, d!, out var entry) ? entry : null)
            .OfType<CatalogueEntry>()
            .DistinctBy(e => e.Key)
            .Select(e => (e.Key, uk ? e.NameUk : e.NameEn))];
    }

    // A teacher with no account of their own cannot be followed.
    private static async Task<(Guid Id, string Name)?> TeacherOfAsync(IServiceProvider services, ScheduleSlot slot, CancellationToken cancellationToken)
    {
        var instructor = slot.InstructorId is { } instructorId
            ? (await services.GetRequiredService<IStudioInstructorRepository>().GetByIdsAsync([instructorId], cancellationToken).ConfigureAwait(false)).FirstOrDefault()
            : null;
        var actor = instructor?.LinkedActorId ?? (instructor is null && slot.Owner.Kind == SlotOwnerKind.Practitioner ? new PlatformActorId(slot.Owner.Id) : null);
        if (actor is not { } id)
            return null;

        if (instructor?.DisplayName is { Length: > 0 } name)
            return (id.Value, name);

        var profiles = await services.GetRequiredService<IPractitionerProfileRepository>().GetByActorIdsAsync([id], cancellationToken).ConfigureAwait(false);
        return profiles.FirstOrDefault()?.DisplayName is { Length: > 0 } own ? (id.Value, own) : null;
    }

    // A studio class is booked under the person's client card, a teacher's own under their account: both are read.
    private async Task<(bool WithTeacher, bool InSpace)> BookedBeforeAsync(
        IServiceProvider services, PlatformActorId actorId, Guid slotId, Guid? teacher, Guid? space, CancellationToken cancellationToken)
    {
        var earlier = (await bookings.GetUpcomingBookingsAsync(actorId, cancellationToken).ConfigureAwait(false))
            .Concat(await bookings.GetBookingHistoryAsync(actorId, cancellationToken).ConfigureAwait(false))
            .Where(b => b.Status == Confirmed && b.SlotId != slotId)
            .ToList();
        var withTeacher = teacher is not null && earlier.Any(b => b.InstructorActorId == teacher);
        var slots = services.GetRequiredService<IScheduleSlotRepository>();

        // A renter's class booked under the hall's client card was in the hall, not in the space (D52-X109 (5)).
        var inSpace = false;
        foreach (var earlierSlot in earlier.Where(b => b.TenantId == space).Select(b => b.SlotId).Distinct())
        {
            if (await slots.FindByIdAsync(new ScheduleSlotId(earlierSlot), cancellationToken).ConfigureAwait(false) is { } other && IsOwnClassOf(other, space))
            {
                inSpace = true;
                break;
            }
        }

        var own = await services.GetRequiredService<IBookingRepository>().FindByActorSubjectAsync(actorId, cancellationToken).ConfigureAwait(false);
        foreach (var booking in own.Where(b => b.Status == BookingStatus.Confirmed && b.SlotId.Value != slotId))
        {
            if ((withTeacher || teacher is null) && (inSpace || space is null))
                break;

            if (await slots.FindByIdAsync(new ScheduleSlotId(booking.SlotId.Value), cancellationToken).ConfigureAwait(false) is not { } other)
                continue;

            withTeacher |= teacher is not null && (await TeacherOfAsync(services, other, cancellationToken).ConfigureAwait(false))?.Id == teacher;
            inSpace |= IsOwnClassOf(other, space);
        }

        return (withTeacher, inSpace);
    }

    private static bool IsOwnClassOf(ScheduleSlot slot, Guid? space) =>
        space is not null && slot.Owner.Kind == SlotOwnerKind.Studio && slot.TenantId?.Value == space;

    private static HiddenBannerKind PromptKindOf(AfterBookingRowKind kind) => kind switch
    {
        AfterBookingRowKind.Discipline => HiddenBannerKind.AfterBookingDiscipline,
        AfterBookingRowKind.Teacher => HiddenBannerKind.AfterBookingTeacher,
        _ => HiddenBannerKind.AfterBookingSpace,
    };

    private static AfterBookingRowKind? RowKindOf(HiddenBannerKind kind) => kind switch
    {
        HiddenBannerKind.AfterBookingDiscipline => AfterBookingRowKind.Discipline,
        HiddenBannerKind.AfterBookingTeacher => AfterBookingRowKind.Teacher,
        HiddenBannerKind.AfterBookingSpace => AfterBookingRowKind.Space,
        _ => null,
    };
}
