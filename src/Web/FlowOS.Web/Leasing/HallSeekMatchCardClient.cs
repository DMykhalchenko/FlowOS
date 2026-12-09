// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HallSeeks;

namespace FlowOS.Web.Leasing;

/// <summary>The hall a «Потребує дії» match row (D52-X63x (4), #12375) leads to: the hall as the search would show it, the first free start on the day the request asks for, and the length it asks for.</summary>
public sealed record HallSeekMatchCard(FoundHall Hall, DateTimeOffset Start, int Minutes);

public interface IHallSeekMatchCardClient
{
    /// <summary><paramref name="minutes"/> is the length the teacher picked on the sheet; null is the length the request asks for. Null when the notice is not this teacher's, its request is no longer open, or the hall has no free run on the asked day: the page then shows the plain search.</summary>
    Task<HallSeekMatchCard?> OpenAsync(PlatformActorId teacher, IReadOnlyCollection<TenantId> ownStudios, Guid noticeId, int? minutes, CancellationToken cancellationToken);
}

/// <summary>One DI scope per call (ADR-0014).</summary>
public sealed class HallSeekMatchCardClient(IServiceScopeFactory scopes) : IHallSeekMatchCardClient
{
    public async Task<HallSeekMatchCard?> OpenAsync(
        PlatformActorId teacher, IReadOnlyCollection<TenantId> ownStudios, Guid noticeId, int? minutes, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var notice = (await sp.GetRequiredService<IHallSeekNoticeRepository>().ListByIdsAsync([HallSeekNoticeId.From(noticeId)], cancellationToken).ConfigureAwait(false))
            .FirstOrDefault();
        if (notice is null || notice.TeacherActorId != teacher)
            return null;

        var now = sp.GetRequiredService<TimeProvider>().GetUtcNow();
        var request = await sp.GetRequiredService<IHallSeekRepository>().FindByIdAsync(notice.RequestId, cancellationToken).ConfigureAwait(false);
        if (request is null || !request.IsOpenAt(now) || request.TeacherActorId != teacher || request.WhenDays == HallSeekDays.None)
            return null;

        var today = DateOnly.FromDateTime(sp.GetRequiredService<FlowOS.Web.Scheduling.StudioTime>().ToDisplay(now).Date);
        var date = SpaceHallSeekClient.FirstDateOf(request.WhenDays, today);
        var length = minutes ?? (int)request.Duration;
        var notBefore = SpaceHallSeekClient.StartOptions(request.When)[0];

        var hall = await sp.GetRequiredService<FindFreeHallsHandler>()
            .HandleForHallAsync(teacher, notice.HallId, date, length, notBefore, now, ownStudios, cancellationToken).ConfigureAwait(false);

        return hall is null ? null : new HallSeekMatchCard(hall, hall.FreeStartsUtc[0], length);
    }
}
