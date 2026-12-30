// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.Events;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.SEO;
using FlowOS.Web.SEO.IndexNow;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

/// <summary>
/// The practitioner-activation half of IndexNow (#5628): a profile that becomes public is announced at
/// <c>/p/{slug}</c>, and nothing the public surface would hide is.
/// </summary>
public sealed class PractitionerProfileActivatedIndexNowHandlerTests
{
    private static readonly PlatformActorId Actor = new(Guid.NewGuid());

    [Fact]
    public async Task Announces_the_profile_address_when_the_profile_is_public()
    {
        var (handler, announced) = Build(new PublicPractitionerRef(Actor, "olena-yoga"));

        await handler.HandleAsync(Activated(), CancellationToken.None);

        Assert.Equal(["/p/olena-yoga"], announced);
    }

    /// <summary>
    /// The read is the sitemap's own public-visibility read, so a profile that is Draft, suspended or an
    /// internal actor by the time the outbox drains is absent from it and must not be announced.
    /// </summary>
    [Fact]
    public async Task Announces_nothing_when_the_profile_is_not_public_at_drain_time()
    {
        var (handler, announced) = Build();

        await handler.HandleAsync(Activated(), CancellationToken.None);

        Assert.Empty(announced);
    }

    /// <summary>
    /// A slug shaped like a phone number is never advertised, whatever the status (#6937) — the sitemap
    /// skips it, so IndexNow must too, or a search engine is told about an address the sitemap withholds.
    /// </summary>
    [Fact]
    public async Task Announces_nothing_for_a_slug_that_looks_like_a_phone_number()
    {
        var (handler, announced) = Build(new PublicPractitionerRef(Actor, "380-50-123-45-67"));

        await handler.HandleAsync(Activated(), CancellationToken.None);

        Assert.Empty(announced);
    }

    [Fact]
    public async Task Announces_only_the_activated_profile_not_other_public_ones()
    {
        var other = new PlatformActorId(Guid.NewGuid());
        var (handler, announced) = Build(
            new PublicPractitionerRef(other, "ivan-pilates"),
            new PublicPractitionerRef(Actor, "olena-yoga"));

        await handler.HandleAsync(Activated(), CancellationToken.None);

        Assert.Equal(["/p/olena-yoga"], announced);
    }

    /// <summary>#10314 — a thin profile is not announced: the sitemap leaves it out by the same rule (a bio of 100 characters and a class in the ±30-day window).</summary>
    [Fact]
    public async Task Announces_nothing_when_the_bio_is_shorter_than_the_line()
    {
        var (handler, announced) = Build(bio: new string('а', PublicPageIndexing.MinBioLength - 1), hasClass: true, new PublicPractitionerRef(Actor, "olena-yoga"));

        await handler.HandleAsync(Activated(), CancellationToken.None);

        Assert.Empty(announced);
    }

    [Fact]
    public async Task Announces_nothing_when_the_teacher_has_no_class_in_the_window()
    {
        var (handler, announced) = Build(bio: LongBio, hasClass: false, new PublicPractitionerRef(Actor, "olena-yoga"));

        await handler.HandleAsync(Activated(), CancellationToken.None);

        Assert.Empty(announced);
    }

    private static readonly string LongBio = new('а', PublicPageIndexing.MinBioLength);

    private static readonly DateTimeOffset OccurredAt = new(2026, 11, 6, 12, 0, 0, TimeSpan.Zero);

    private static OutboxMessage Activated() =>
        OutboxMessage.For(
            tenantId: null,
            typeof(PractitionerProfileActivated).FullName!,
            JsonSerializer.Serialize(new PractitionerProfileActivated(
                Actor, new PractitionerProfileId(Guid.NewGuid()), OccurredAt)),
            OccurredAt);

    private static (PractitionerProfileActivatedIndexNowHandler Handler, List<string> Announced) Build(
        params PublicPractitionerRef[] publicProfiles) => Build(LongBio, hasClass: true, publicProfiles);

    private static (PractitionerProfileActivatedIndexNowHandler Handler, List<string> Announced) Build(
        string bio, bool hasClass, params PublicPractitionerRef[] publicProfiles)
    {
        var announced = new List<string>();

        var repository = Substitute.For<IPractitionerProfileRepository>();
        repository.ListPublicProfilesAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<PublicPractitionerRef>>(publicProfiles));
        var profile = PractitionerProfile.Create(Actor, "Олена Йога");
        profile.SetBio(new PractitionerBio(bio));
        repository.GetByActorIdsAsync(Arg.Any<IReadOnlyList<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<PractitionerProfile>>([profile]));

        var activity = new PublicClassActivity(hasClass ? new HashSet<Guid> { Actor.Value } : [], new HashSet<Guid>());
        var services = new ServiceCollection()
            .AddSingleton(repository)
            .AddSingleton<IIndexNowSubmitter>(new RecordingSubmitter(announced))
            .AddSingleton<IPublicClassActivity>(new FixedActivity(activity))
            .BuildServiceProvider();

        return (new PractitionerProfileActivatedIndexNowHandler(
            services.GetRequiredService<IServiceScopeFactory>()), announced);
    }

    private sealed class FixedActivity(PublicClassActivity activity) : IPublicClassActivity
    {
        public Task<PublicClassActivity> GetAsync(CancellationToken cancellationToken) => Task.FromResult(activity);
    }

    // Hand-written: the submitter interface is internal, which a NSubstitute proxy cannot implement.
    private sealed class RecordingSubmitter(List<string> announced) : IIndexNowSubmitter
    {
        public Task SubmitAsync(string path, CancellationToken ct)
        {
            announced.Add(path);
            return Task.CompletedTask;
        }

        public Task<bool> SubmitManyAsync(IReadOnlyList<string> paths, CancellationToken ct)
        {
            announced.AddRange(paths);
            return Task.FromResult(true);
        }
    }
}
