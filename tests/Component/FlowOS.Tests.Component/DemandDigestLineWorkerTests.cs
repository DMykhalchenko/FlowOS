// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications;
using FlowOS.Web.Notifications.Letter;
using FlowOS.Web.Relationships;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X63v (5) (#12375) — «Підсумок дня»: one line about a group of «Шукаю» requests that formed during the last day.
public sealed class DemandDigestLineWorkerTests
{
    private static readonly DateTimeOffset Now = new(2099, 3, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly IReleaseFlagGate _flags = Substitute.For<IReleaseFlagGate>();
    private readonly IPublicDemandReader _reader = Substitute.For<IPublicDemandReader>();
    private readonly FakeDemand _demand = new();
    private readonly IPractitionerProfileRepository _profiles = Substitute.For<IPractitionerProfileRepository>();
    private readonly IDigestPreferenceRepository _digests = Substitute.For<IDigestPreferenceRepository>();
    private readonly INotificationRepository _notifications = Substitute.For<INotificationRepository>();
    private readonly List<NotificationRequest> _requested = [];
    private IPractitionerHiddenActors _hidden = new AllVisiblePractitionerHiddenActors();

    public DemandDigestLineWorkerTests()
    {
        _flags.IsEnabled(ReleaseFlags.RelationshipsSeek).Returns(true);
        _notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                _requested.Add(call.Arg<NotificationRequest>());
                return true;
            });
    }

    [Fact]
    public async Task AGroupFormedToday_IsOneDigestLine_ForATeacherOfThatDisciplineAndCity()
    {
        var teacher = Teacher("Київ", DigestCadence.Daily);
        Requests(Now.AddHours(-2), Now.AddHours(-1), Now.AddHours(-1));

        await RunAsync();

        var line = Assert.Single(_requested);
        Assert.Equal(DemandNotificationTemplateKeys.NewGroupNearby, line.TemplateKey);
        Assert.Equal(RecipientRef.ForActor(teacher.ActorId.Value).ToString(), line.RecipientRef);
        Assert.True(line.IsDigest);
        Assert.Equal("3 людини", line.Parameters["People"]);
        Assert.Equal("вечір", line.Parameters["Part"]);
        Assert.Equal("Київ", line.Parameters["Place"]);
    }

    [Fact]
    public void TheDigest_SaysWhatTheGroupLooksFor()
    {
        using var provider = new ServiceCollection().AddLogging().AddLocalization(o => o.ResourcesPath = "Resources").BuildServiceProvider();
        var localizer = provider.GetRequiredService<IStringLocalizer<SharedResource>>();
        var templates = new EmailTemplateResolver(localizer, Microsoft.Extensions.Logging.Abstractions.NullLogger<EmailTemplateResolver>.Instance);
        var item = NotificationRequest.Create(
            null, NotificationChannel.Email, DemandNotificationTemplateKeys.NewGroupNearby, RecipientRef.ForActor(Guid.NewGuid()).ToString(), "demand:Yin",
            channelConfigured: true, duplicateRequest: false, isDigest: true,
            parameters: new Dictionary<string, string> { ["Discipline"] = "Інь-йога", ["Part"] = "вечір", ["Place"] = "Поділ", ["People"] = "4 людини" });

        var (_, body, _) = DigestDispatchWorker.Render([item], templates, localizer, new Letters());

        Assert.Contains("Інь-йога, вечір, Поділ — 4 людини", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AGroupThatAlreadyExistedADayAgo_IsNotNew()
    {
        Teacher("Київ", DigestCadence.Daily);
        Requests(Now.AddDays(-3), Now.AddDays(-3), Now.AddDays(-2), Now.AddHours(-1));

        await RunAsync();

        Assert.Empty(_requested);
    }

    [Fact]
    public async Task ATeacherWithoutADailyDigest_OrFromAnotherCity_GetsNothing()
    {
        Teacher("Київ", DigestCadence.Off);
        Teacher("Львів", DigestCadence.Daily);
        Requests(Now.AddHours(-1), Now.AddHours(-1), Now.AddHours(-1));

        await RunAsync();

        Assert.Empty(_requested);
    }

    [Fact]
    public async Task ADraftASuspendedOrAHiddenTeacher_IsNotTold()
    {
        Teacher("Київ", DigestCadence.Daily, published: false);
        Teacher("Київ", DigestCadence.Daily).Suspend("test");
        var hidden = Teacher("Київ", DigestCadence.Daily);
        var visible = Teacher("Київ", DigestCadence.Daily);
        var projection = Substitute.For<IPractitionerHiddenActors>();
        projection.GetAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(new HiddenActorSet(true, [hidden.ActorId]));
        _hidden = projection;
        Requests(Now.AddHours(-1), Now.AddHours(-1), Now.AddHours(-1));

        await RunAsync();

        Assert.Equal(RecipientRef.ForActor(visible.ActorId.Value).ToString(), Assert.Single(_requested).RecipientRef);
    }

    [Fact]
    public async Task WithTheReleaseFlagOff_NothingIsRead()
    {
        _flags.IsEnabled(ReleaseFlags.RelationshipsSeek).Returns(false);

        await RunAsync();

        Assert.Equal(0, _demand.Reads);
        Assert.Empty(_requested);
    }

    private readonly List<PractitionerProfile> _teachers = [];

    private PractitionerProfile Teacher(string city, DigestCadence cadence, bool published = true)
    {
        var teacher = PractitionerProfile.Create(new PlatformActorId(Guid.NewGuid()), $"Teacher {Guid.NewGuid():N}");
        teacher.AddDiscipline(new PractitionerDiscipline("Yin", "Yoga", DisciplineElement.Wood));
        teacher.SetLocation(new FlowOS.Modules.Practitioner.Domain.ValueObjects.Location(city));
        if (published)
            teacher.Activate();
        _teachers.Add(teacher);
        _profiles.GetByDisciplineAsync("Yin", 0, int.MaxValue, Arg.Any<CancellationToken>()).Returns(_teachers);

        var preference = PlatformDigestPreference.Create(teacher.ActorId, cadence);
        _digests.FindAsync(teacher.ActorId, Arg.Any<CancellationToken>()).Returns(preference);
        return teacher;
    }

    private void Requests(params DateTimeOffset[] requestedAt)
    {
        IReadOnlyList<OpenSeekRow> rows = [.. requestedAt.Select(at => new OpenSeekRow(
            Guid.NewGuid(), "Yin", SessionFormat.Group, "kyiv", null, SeekDays.Tuesday, PartsOfDay.Evening, null, null, at))];
        _reader.GetOpenAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(rows);
        _demand.Groups = PublicDemand.Group(rows);
    }

    private async Task RunAsync()
    {
        var taxonomy = Substitute.For<IDisciplineTaxonomyReader>();
        taxonomy.GetAll().Returns([new DisciplineTaxonomyEntry("Yin", "Wood", "Інь-йога")]);
        var clock = new FixedClock();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddLocalization(o => o.ResourcesPath = "Resources");
        services.AddSingleton(_flags);
        services.AddSingleton<IPublicDemandClient>(_demand);
        services.AddSingleton(_reader);
        services.AddSingleton(_profiles);
        services.AddSingleton(_hidden);
        services.AddSingleton(_digests);
        services.AddSingleton(taxonomy);
        services.AddSingleton<ICityReference>(JsonCityReference.FromJson("""{ "version": "v1", "cities": [ { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [] }, { "slug": "lviv", "nameUk": "Львів", "locativeUk": "у Львові", "aliases": [] } ] }"""));
        services.AddSingleton<TimeProvider>(clock);
        services.AddScoped<GetPublicDemandHandler>();
        services.AddScoped(_ => new RequestNotificationHandler(
            _notifications,
            Substitute.For<INotificationPreferenceRepository>(),
            Substitute.For<IPlatformNotificationPreferenceRepository>(),
            Substitute.For<IQuietHoursRepository>(),
            _digests,
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            clock));
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        await DemandDigestLineWorker.RequestAsync(scope.ServiceProvider, Now, CancellationToken.None);
    }

    private sealed class FakeDemand : IPublicDemandClient
    {
        public IReadOnlyList<PublicDemandGroup> Groups { get; set; } = [];

        public int Reads { get; private set; }

        public Task<IReadOnlyList<PublicDemandGroup>> GetAsync(CancellationToken cancellationToken)
        {
            Reads++;
            return Task.FromResult(Groups);
        }

        public Task<string?> FindCityOfAsync(PlatformActorId person, CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }

    private sealed class Letters : IEmailLetterComposer
    {
        public string? Compose(
            string templateKey, string subject, string body,
            IReadOnlyDictionary<string, string>? parameters = null,
            string? absoluteLink = null, string? callToActionText = null, string? origin = null) => null;

        public string? ComposeDigest(string subject, string header, IReadOnlyList<EmailLetterDigestItem> items) => null;
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
