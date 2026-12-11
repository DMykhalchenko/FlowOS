// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using Xunit;

namespace FlowOS.Tests.Unit.CRM.Application;

// #7486 layer 9 (D52-X15) — «З ким обʼєднати?»: «Схожі» by phone, email and name, «Усі учні» after them, and no card the merge would refuse.
public sealed class GetMergeCandidatesQueryHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);
    private readonly FakeClientRepository _repo = new();

    private async Task<Client> AddAsync(Client client)
    {
        await _repo.AddAsync(client, CancellationToken.None);
        return client;
    }

    private Task<MergeCandidates> CandidatesAsync(Client startedFrom, string? term = null) =>
        new GetMergeCandidatesQueryHandler(_repo).HandleAsync(new GetMergeCandidatesQuery(Tenant, startedFrom.Id, term), CancellationToken.None);

    [Fact]
    public async Task TheSamePhoneAndTheSameName_AreSimilar_TheRestAreAll_AndTheCardItselfIsNeither()
    {
        var started = await AddAsync(Client.Create(Tenant, "Олена", "Коваль", "olena@example.com", "+380671234567", gdprConsentGiven: true));
        var samePhone = await AddAsync(Client.Create(Tenant, "Олена", "К.", "k@example.com", "+380671234567", gdprConsentGiven: true));
        var sameName = await AddAsync(Client.Create(Tenant, "олена", "коваль", "other@example.com", null, gdprConsentGiven: true));
        var other = await AddAsync(Client.Create(Tenant, "Оксана", "Ткач", "tkach@example.com", null, gdprConsentGiven: true));

        var found = await CandidatesAsync(started);

        Assert.Equal([(samePhone.Id.Value, MergeSimilarity.SamePhone), (sameName.Id.Value, MergeSimilarity.SameName)],
            found.Similar.Select(c => (c.Client.Id, c.Similarity!.Value)));
        Assert.Equal([other.Id.Value], found.Others.Select(c => c.Client.Id));
        Assert.DoesNotContain(started.Id.Value, found.Others.Concat(found.Similar).Select(c => c.Client.Id));
    }

    [Fact]
    public async Task ACardWithItsWholeNameInTheFirstName_FindsItsNamesake()
    {
        var started = await AddAsync(Client.CreateLinked(Tenant, PlatformActorId.New(), "olena@example.com", "olena.koval"));
        var namesake = await AddAsync(Client.Create(Tenant, started.FirstName, started.LastName, "k@example.com", null, gdprConsentGiven: true, lastNameOptional: true));

        var found = await CandidatesAsync(started);

        Assert.Equal([namesake.Id.Value], found.Similar.Select(c => c.Client.Id));
    }

    [Fact]
    public async Task ACardWithAnotherAccount_IsInNeitherList_ButTheSamePersonsAccountlessCardIs()
    {
        var actor = PlatformActorId.New();
        var started = await AddAsync(Client.CreateLinked(Tenant, actor, "olena@example.com", "Олена Коваль", "+380671234567"));
        var otherAccount = await AddAsync(Client.CreateLinked(Tenant, PlatformActorId.New(), "else@example.com", "Олена Коваль", "+380671234567"));
        var noAccount = await AddAsync(Client.Create(Tenant, "Олена", "К.", "k@example.com", "+380671234567", gdprConsentGiven: true));

        var found = await CandidatesAsync(started);

        var ids = found.Similar.Concat(found.Others).Select(c => c.Client.Id).ToList();
        Assert.DoesNotContain(otherAccount.Id.Value, ids);
        Assert.Contains(noAccount.Id.Value, ids);
    }

    [Fact]
    public async Task TheCardWithAnAccountStays_WhicheverCardTheHostStartedFrom()
    {
        var linked = await AddAsync(Client.CreateLinked(Tenant, PlatformActorId.New(), "olena@example.com", "Олена Коваль"));
        var bare = await AddAsync(Client.Create(Tenant, "Оля", "Мороз", "olya@example.com", null, gdprConsentGiven: true));
        var plain = await AddAsync(Client.Create(Tenant, "Ірина", "Бойко", "iryna@example.com", null, gdprConsentGiven: true));

        var fromBare = await CandidatesAsync(bare);
        var fromLinked = await CandidatesAsync(linked);

        Assert.True(fromBare.Others.Single(c => c.Client.Id == linked.Id.Value).CandidateSurvives);
        Assert.False(fromBare.Others.Single(c => c.Client.Id == plain.Id.Value).CandidateSurvives);
        Assert.False(fromLinked.Others.Single(c => c.Client.Id == bare.Id.Value).CandidateSurvives);
    }

    [Fact]
    public async Task ABlockedCardIsNotOfferedToJoinAnUnblockedOne_ButAnUnblockedOneMayJoinABlockedCard()
    {
        var active = await AddAsync(Client.Create(Tenant, "Оля", "Мороз", "olya@example.com", null, gdprConsentGiven: true));
        var blocked = await AddAsync(Client.Create(Tenant, "Ірина", "Бойко", "iryna@example.com", null, gdprConsentGiven: true));
        blocked.Block();

        var fromActive = await CandidatesAsync(active);
        var fromBlocked = await CandidatesAsync(blocked);

        Assert.DoesNotContain(blocked.Id.Value, fromActive.Others.Select(c => c.Client.Id));
        Assert.Contains(active.Id.Value, fromBlocked.Others.Select(c => c.Client.Id));
    }

    [Fact]
    public async Task AMergedCardIsGone_FromTheListsAndAsAStart()
    {
        var survivor = await AddAsync(Client.Create(Tenant, "Оля", "Мороз", "olya@example.com", null, gdprConsentGiven: true));
        var retired = await AddAsync(Client.Create(Tenant, "Оля", "М.", "m@example.com", null, gdprConsentGiven: true));
        var third = await AddAsync(Client.Create(Tenant, "Ірина", "Бойко", "iryna@example.com", null, gdprConsentGiven: true));
        survivor.MergeFrom(retired, Now);

        var fromSurvivor = await CandidatesAsync(survivor);
        var fromRetired = await CandidatesAsync(retired);

        Assert.Equal([third.Id.Value], fromSurvivor.Others.Select(c => c.Client.Id));
        Assert.Same(MergeCandidates.None, fromRetired);
    }

    [Fact]
    public async Task ASearchNarrowsBothLists()
    {
        var started = await AddAsync(Client.Create(Tenant, "Олена", "Коваль", "olena@example.com", "+380671234567", gdprConsentGiven: true));
        await AddAsync(Client.Create(Tenant, "Олена", "К.", "k@example.com", "+380671234567", gdprConsentGiven: true));
        var tkach = await AddAsync(Client.Create(Tenant, "Оксана", "Ткач", "tkach@example.com", null, gdprConsentGiven: true));
        await AddAsync(Client.Create(Tenant, "Ірина", "Бойко", "iryna@example.com", null, gdprConsentGiven: true));

        var found = await CandidatesAsync(started, "ткач");

        Assert.Empty(found.Similar);
        Assert.Equal([tkach.Id.Value], found.Others.Select(c => c.Client.Id));
    }
}
