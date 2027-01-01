// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Domain.Zoom;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using FlowOS.Web.Billing;
using FlowOS.Web.Feeds;
using FlowOS.Web.Integrations;
using FlowOS.Web.Messenger;
using FlowOS.Web.Practitioner;

namespace FlowOS.Web.Settings;

// The states on the second line of the «Викладання» settings rows (#13632, board SettingsPlaceTeach). A fact that could not be read is null: the row then shows none.
public sealed record TeacherSettingsFacts(
    bool? CalendarConnected = null,
    bool? InstagramConnected = null,
    bool? ZoomConnected = null,
    bool? FeedOn = null,
    SpaceTariffFact? Tariff = null,
    // #10874 — the address of the teacher's own page, for the link in a bio.
    string? PageSlug = null,
    bool? AdsConversionsConnected = null);

public interface ITeacherSettingsFactsClient
{
    // The public feed and the tariff are an independent teacher's: nobody else has those rows.
    Task<TeacherSettingsFacts> GetAsync(PlatformActorId teacher, bool isIndependent, string baseUri, CancellationToken cancellationToken);
}

// The twin of SpaceSettingsFactsClient: it composes clients that isolate their own scope (ADR-0014), reads one after another, and each read that fails costs its row its state and no more.
public sealed class TeacherSettingsFactsClient : ITeacherSettingsFactsClient
{
    private readonly IPractitionerGoogleCalendarClient _calendar;
    private readonly IPractitionerInstagramClient _instagram;
    private readonly IZoomClient _zoom;
    private readonly IAdsConversionsClient _ads;
    private readonly IPublicCalendarFeedClient _feed;
    private readonly ISubscriptionBillingClient _billing;
    private readonly IPractitionerClient _profiles;
    private readonly ILogger<TeacherSettingsFactsClient> _logger;

    public TeacherSettingsFactsClient(
        IPractitionerGoogleCalendarClient calendar, IPractitionerInstagramClient instagram, IZoomClient zoom, IAdsConversionsClient ads, IPublicCalendarFeedClient feed,
        ISubscriptionBillingClient billing, IPractitionerClient profiles, ILogger<TeacherSettingsFactsClient> logger)
    {
        _calendar = calendar;
        _instagram = instagram;
        _zoom = zoom;
        _ads = ads;
        _feed = feed;
        _billing = billing;
        _profiles = profiles;
        _logger = logger;
    }

    public async Task<TeacherSettingsFacts> GetAsync(PlatformActorId teacher, bool isIndependent, string baseUri, CancellationToken cancellationToken) => new(
        CalendarConnected: await ReadAsync(nameof(TeacherSettingsFacts.CalendarConnected), async () => (bool?)IsConnected((await _calendar.GetStatusAsync(teacher, cancellationToken)).Status)),
        InstagramConnected: await ReadAsync(nameof(TeacherSettingsFacts.InstagramConnected), async () => (bool?)(await _instagram.GetAsync(teacher.Value, cancellationToken) is not null)),
        ZoomConnected: _zoom.IsEnabled ? await ReadAsync(nameof(TeacherSettingsFacts.ZoomConnected), async () => (bool?)((await _zoom.GetConnectionAsync(teacher, cancellationToken)).Status == ZoomConnectionStatus.Connected)) : null,
        FeedOn: isIndependent ? await ReadAsync(nameof(TeacherSettingsFacts.FeedOn), async () => (bool?)(await _feed.GetPractitionerStatusAsync(teacher, baseUri, cancellationToken)).IsActive) : null,
        Tariff: isIndependent ? await ReadAsync(nameof(TeacherSettingsFacts.Tariff), async () => SpaceSettingsFactsClient.Tariff(await _billing.GetForPractitionerAsync(teacher, cancellationToken))) : null,
        PageSlug: await ReadAsync(nameof(TeacherSettingsFacts.PageSlug), async () => (await _profiles.GetOwnProfileAsync(teacher, cancellationToken))?.Slug),
        AdsConversionsConnected: _ads.IsEnabled ? await ReadAsync(nameof(TeacherSettingsFacts.AdsConversionsConnected), async () => (await _ads.GetAsync(new AdsConversionsOwner(teacher), cancellationToken))?.IsConnected) : null);

    private static bool IsConnected(PractitionerIntegrationStatus status) =>
        status is PractitionerIntegrationStatus.Connected or PractitionerIntegrationStatus.Syncing;

    private async Task<T?> ReadAsync<T>(string fact, Func<Task<T?>> read)
    {
        try
        {
            return await read();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Settings state {Fact} could not be read; its row shows none", fact);
            return default;
        }
    }
}
