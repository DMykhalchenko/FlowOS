// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Events;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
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

    private static readonly DateTimeOffset OccurredAt = new(2026, 11, 6, 12, 0, 0, TimeSpan.Zero);

    private static OutboxMessage Activated() =>
        OutboxMessage.For(
            tenantId: null,
            typeof(PractitionerProfileActivated).FullName!,
            JsonSerializer.Serialize(new PractitionerProfileActivated(
                Actor, new PractitionerProfileId(Guid.NewGuid()), OccurredAt)),
            OccurredAt);

    private static (PractitionerProfileActivatedIndexNowHandler Handler, List<string> Announced) Build(
        params PublicPractitionerRef[] publicProfiles)
    {
        var announced = new List<string>();

        var repository = Substitute.For<IPractitionerProfileRepository>();
        repository.ListPublicProfilesAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<PublicPractitionerRef>>(publicProfiles));

        var services = new ServiceCollection()
            .AddSingleton(repository)
            .AddSingleton<IIndexNowSubmitter>(new RecordingSubmitter(announced))
            .BuildServiceProvider();

        return (new PractitionerProfileActivatedIndexNowHandler(
            services.GetRequiredService<IServiceScopeFactory>()), announced);
    }

    // Hand-written: the submitter interface is internal, which a NSubstitute proxy cannot implement.
    private sealed class RecordingSubmitter(List<string> announced) : IIndexNowSubmitter
    {
        public Task SubmitAsync(string path, CancellationToken ct)
        {
            announced.Add(path);
            return Task.CompletedTask;
        }
    }
}
