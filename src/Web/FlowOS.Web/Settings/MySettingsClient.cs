// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Web.Account;
using FlowOS.Web.CRM;
using FlowOS.Web.Errors;
using FlowOS.Web.Localization;
using FlowOS.Web.Messenger;
using FlowOS.Web.Notifications;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using FlowOS.Web.Shell;
using FlowOS.Web.Student;
using FlowOS.Web.Telegram;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Settings;

// #13890 — the rules are those of the web's «Профіль і вхід» (PersonalInfoSettingsBody) and «Сповіщення» (NotificationsSettingsBody, the account's part), asked through the same clients.
internal sealed class MySettingsClient(
    IPractitionerClient practitioners,
    IStudentClient students,
    IPersonFactsReader people,
    IPersonAvatarClient photos,
    ICityReference cities,
    INotificationsAdminClient notifications,
    ITelegramConnectClient telegram,
    IPlatformMessengerConnectClient messenger,
    ICrmAdminClient crm,
    IServiceScopeFactory scopes,
    TimeProvider clock,
    IStringLocalizer<PublicResource> text,
    IStringLocalizer<SharedResource> shared) : IMySettingsClient
{
    public async Task<MyProfile> GetProfileAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        var person = await people.ReadAsync(actor, cancellationToken);
        return new MyProfile(person.Name, (await HeldAsync(actor, cancellationToken)).City, person.Initial, person.PhotoSrc);
    }

    public async Task<SettingSaved> SaveNameAsync(PlatformActorId actor, string name, CancellationToken cancellationToken)
    {
        var asked = name.Trim();
        var refusal = asked.Length == 0 ? text["SecuritySettings.Status.DisplayNameRequired"].Value : null;
        if (refusal is null)
        {
            var (renamed, rejection) = await DomainAction.TryAsync(() => AccountEndpoints.RenameFacetsAsync(
                () => practitioners.SetDisplayNameAsync(actor, asked, cancellationToken),
                () => students.SetDisplayNameAsync(actor, asked, cancellationToken)));
            refusal = rejection is not null ? Words(rejection) : renamed ? null : text["SecuritySettings.Status.NoProfile"].Value;
        }

        return refusal is null ? new SettingSaved(asked) : new SettingSaved((await HeldAsync(actor, cancellationToken)).Name, refusal);
    }

    public async Task<SettingSaved> SaveCityAsync(PlatformActorId actor, string city, CancellationToken cancellationToken)
    {
        var held = await HeldAsync(actor, cancellationToken);
        var asked = ProfileCity.Normalise(city, cities);
        // As on the web: a city can be changed and not removed.
        if (asked.Length == 0)
            return new SettingSaved(held.City);
        if (!held.Teaches && !held.Learns)
            return new SettingSaved(held.City, text["SecuritySettings.Status.LocationNoProfile"].Value);

        var rejection = await DomainAction.TryAsync(async () =>
        {
            if (held.Teaches)
                await practitioners.SetLocationAsync(actor, asked, cancellationToken);
            if (held.Learns)
                await students.SetLocationAsync(actor, asked, cancellationToken);
        });
        return rejection is null ? new SettingSaved(asked) : new SettingSaved(held.City, Words(rejection));
    }

    public Task<PhotoSaved> SavePhotoAsync(PlatformActorId actor, string contentType, byte[] photo, CancellationToken cancellationToken) =>
        ChangePhotoAsync(actor, async () =>
        {
            using var stream = new MemoryStream(photo, writable: false);
            await photos.SetAsync(actor, contentType, stream, cancellationToken);
        }, cancellationToken);

    public Task<PhotoSaved> RemovePhotoAsync(PlatformActorId actor, CancellationToken cancellationToken) =>
        ChangePhotoAsync(actor, () => photos.ClearAsync(actor, cancellationToken), cancellationToken);

    public async Task<MyNoticeSettings> GetNoticesAsync(PlatformActorId actor, string timeZoneId, CancellationToken cancellationToken)
    {
        List<NoticeChannel> channels = [.. await TelegramAsync(actor, cancellationToken)];
        channels.AddRange((await messenger.GetAsync(actor.Value, cancellationToken))
            .Where(s => s.Available)
            .Select(s => new NoticeChannel(
                s.Surface == MessengerSurface.Instagram ? NoticeChannelKind.Instagram : NoticeChannelKind.Facebook, null, s.DisplayName,
                s.State == PlatformMessengerConnectionState.Connected, s.State == PlatformMessengerConnectionState.AwaitingMessage)));
        return new MyNoticeSettings(channels, await QuietHoursAsync(actor, timeZoneId, cancellationToken));
    }

    public async Task<QuietHoursSaved> SaveQuietHoursAsync(PlatformActorId actor, bool isEnabled, TimeOnly start, TimeOnly end, string timeZoneId, CancellationToken cancellationToken) =>
        await AnswerAsync(await notifications.SetQuietHoursAsync(actor.Value, isEnabled, start, end, timeZoneId, cancellationToken), actor, timeZoneId, cancellationToken);

    public async Task<QuietHoursSaved> SavePassThroughAsync(PlatformActorId actor, QuietHoursPassThrough passThrough, string timeZoneId, CancellationToken cancellationToken) =>
        await AnswerAsync(await notifications.SetQuietHoursExceptionsAsync(actor.Value, passThrough, timeZoneId, cancellationToken), actor, timeZoneId, cancellationToken);

    public async Task<NoticeChannelLink> ConnectAsync(PlatformActorId actor, NoticeChannelKind channel, Guid? spaceId, CancellationToken cancellationToken)
    {
        if (channel == NoticeChannelKind.Telegram)
        {
            // The space is named by the request, so it is held to those the person learns at.
            var theirs = spaceId is { } space && (await crm.GetStudiosWhereActorIsClientAsync(actor.Value, cancellationToken)).Any(s => s.TenantId.Value == space);
            var address = theirs ? (await telegram.GetAsync(spaceId!.Value, actor.Value, cancellationToken)).DeepLink : null;
            return new NoticeChannelLink(address, address is null ? shared["Notifications.SaveFailed"].Value : null);
        }

        var (link, rejection) = await DomainAction.TryAsync(() =>
            messenger.ConnectAsync(actor.Value, channel == NoticeChannelKind.Instagram ? MessengerSurface.Instagram : MessengerSurface.Facebook, cancellationToken));
        return new NoticeChannelLink(link, rejection is null ? null : rejection.IsKnown ? rejection.Message : shared["Notifications.SaveFailed"].Value);
    }

    // What stands is read back: a change that lost to another one of the same account leaves the photo that was stored.
    private async Task<PhotoSaved> ChangePhotoAsync(PlatformActorId actor, Func<Task> change, CancellationToken cancellationToken)
    {
        var rejection = await DomainAction.TryAsync(change);
        return new PhotoSaved((await people.ReadAsync(actor, cancellationToken)).PhotoSrc, rejection is null ? null : Words(rejection));
    }

    private async Task<(string Name, string City, bool Teaches, bool Learns)> HeldAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        var teacher = await practitioners.GetOwnProfileAsync(actor, cancellationToken);
        var student = await students.GetOwnProfileAsync(actor, cancellationToken);
        return ((teacher?.DisplayName ?? student?.DisplayName)?.Trim() ?? string.Empty, (teacher?.Location ?? student?.Location)?.Trim() ?? string.Empty, teacher is not null, student is not null);
    }

    // FlowOS's own bot delivers for every space that has none of the person's (#12203), so with it there is nothing to connect by space.
    private async Task<IReadOnlyList<NoticeChannel>> TelegramAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        if (await telegram.HasActivePlatformBindingAsync(actor.Value, cancellationToken))
            return [new NoticeChannel(NoticeChannelKind.Telegram, null, null, Connected: true)];

        var spaces = await crm.GetStudiosWhereActorIsClientAsync(actor.Value, cancellationToken);
        await using var scope = scopes.CreateAsyncScope();
        var bindings = scope.ServiceProvider.GetRequiredService<ITelegramIdentityBindingRepository>();
        var bots = scope.ServiceProvider.GetRequiredService<ITelegramBotIdentityProvider>();
        List<NoticeChannel> channels = [];
        foreach (var (space, _, name) in spaces)
        {
            // Read past ITelegramConnectClient.GetAsync, which makes a new link each time it is asked and ends the one the person may be on the way with.
            var connected = await bindings.FindActiveByActorIdAsync(space, actor, cancellationToken) is not null;
            if (connected || !string.IsNullOrWhiteSpace(await bots.GetBotUsernameAsync(space, cancellationToken)))
                channels.Add(new NoticeChannel(NoticeChannelKind.Telegram, space.Value, name, connected));
        }

        return channels;
    }

    private async Task<QuietHoursSaved> AnswerAsync(NotificationsAdminResult<QuietHoursDto> result, PlatformActorId actor, string timeZoneId, CancellationToken cancellationToken) =>
        result.Kind == NotificationsAdminResultKind.Success
            ? new QuietHoursSaved(ByClockOf(result.Value!, timeZoneId))
            : new QuietHoursSaved(await QuietHoursAsync(actor, timeZoneId, cancellationToken), result.Message ?? shared["Notifications.SaveFailed"].Value);

    private async Task<QuietHoursDto> QuietHoursAsync(PlatformActorId actor, string timeZoneId, CancellationToken cancellationToken) =>
        ByClockOf((await notifications.GetQuietHoursAsync(actor.Value, timeZoneId, cancellationToken)).Value ?? QuietHoursDto.Disabled(timeZoneId), timeZoneId);

    // The window is kept by the clock it was set by, and the person reads their own.
    private QuietHoursDto ByClockOf(QuietHoursDto stored, string timeZoneId)
    {
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out _))
            return stored;

        var now = clock.GetUtcNow();
        return stored with
        {
            Start = QuietHoursClock.Convert(stored.Start, stored.TimeZoneId, timeZoneId, now),
            End = QuietHoursClock.Convert(stored.End, stored.TimeZoneId, timeZoneId, now),
            TimeZoneId = timeZoneId,
        };
    }

    private string Words(DomainRejection rejection) => rejection.IsKnown ? rejection.Message : text["SecuritySettings.SaveError"].Value;
}
