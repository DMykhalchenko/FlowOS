// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Taxonomy;

namespace FlowOS.Web.Settings;

/// <summary>The person's own settings for a screen with no server behind it (#13890): the app's «Профіль і вхід» and «Сповіщення». A refusal is an answer, not an exception.</summary>
public interface IMySettingsClient
{
    Task<MyProfile> GetProfileAsync(PlatformActorId actor, CancellationToken cancellationToken);

    Task<SettingSaved> SaveNameAsync(PlatformActorId actor, string name, CancellationToken cancellationToken);

    Task<SettingSaved> SaveCityAsync(PlatformActorId actor, string city, CancellationToken cancellationToken);

    Task<PhotoSaved> SavePhotoAsync(PlatformActorId actor, string contentType, byte[] photo, CancellationToken cancellationToken);

    Task<PhotoSaved> RemovePhotoAsync(PlatformActorId actor, CancellationToken cancellationToken);

    /// <param name="timeZoneId">The clock the person reads: the quiet hours come back by it.</param>
    Task<MyNoticeSettings> GetNoticesAsync(PlatformActorId actor, string timeZoneId, CancellationToken cancellationToken);

    Task<QuietHoursSaved> SaveQuietHoursAsync(PlatformActorId actor, bool isEnabled, TimeOnly start, TimeOnly end, string timeZoneId, CancellationToken cancellationToken);

    Task<QuietHoursSaved> SavePassThroughAsync(PlatformActorId actor, QuietHoursPassThrough passThrough, string timeZoneId, CancellationToken cancellationToken);

    /// <summary>Makes the one-time link; an earlier one stops working, so it is asked for on a press and never while reading.</summary>
    Task<NoticeChannelLink> ConnectAsync(PlatformActorId actor, NoticeChannelKind channel, Guid? spaceId, CancellationToken cancellationToken);
}
