// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Web.Leasing;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Leasing;

// #7361 slice 3. The doubles are the repositories at the module edges; the handler, the terms and the pricing are the real ones, so what is
// pinned is what the client DOES with them: the studio's own zone, the signed-in requester, and a refusal that carries a code.
public sealed class RentHallClientTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 18, 6, 0, 0, TimeSpan.Zero);

    // 15:00Z on 20 Oct is 18:00 in Kyiv (summer time ends on the 25th): the first hour of the studio's evening window, but 15:00 in UTC.
    private static readonly DateTimeOffset Start = new(2026, 10, 20, 15, 0, 0, TimeSpan.Zero);

    private readonly ITenantRepository _tenants = Substitute.For<ITenantRepository>();
    private readonly IRentalTermsRepository _terms = Substitute.For<IRentalTermsRepository>();
    private readonly IHallRentalRequestRepository _requests = Substitute.For<IHallRentalRequestRepository>();
    private readonly IHostLeaseRepository _leases = Substitute.For<IHostLeaseRepository>();
    private readonly IHallWindowAvailability _availability = Substitute.For<IHallWindowAvailability>();
    private readonly IStudioHallDirectory _directory = Substitute.For<IStudioHallDirectory>();
    private readonly IPlanQuotaQuery _quota = Substitute.For<IPlanQuotaQuery>();
    private readonly IPractitionerProfileRepository _profiles = Substitute.For<IPractitionerProfileRepository>();
    private readonly Tenant _studio = Tenant.Create(TenantId.New(), "Studio", "studio");
    private readonly Guid _hall = Guid.NewGuid();

    public RentHallClientTests()
    {
        _studio.UpdateStudioSettings("test", "вул. Хрещатик, 1", "Київ", null, null, "Europe/Kyiv", GeoCoordinates.Create(50.45, 30.52), Now);
        _tenants.FindAsync(_studio.Id, Arg.Any<CancellationToken>()).Returns(_studio);
        _directory.ListHallIdsAsync(_studio.Id, Arg.Any<CancellationToken>()).Returns([_hall]);
        _quota.LimitAsync(Arg.Any<TenantId>(), Arg.Any<QuotaKind>(), Arg.Any<CancellationToken>()).Returns((int?)null);
        _requests.ListConfirmedOverlappingAsync(default, default, default, default, default, default)
            .ReturnsForAnyArgs(Task.FromResult<IReadOnlyList<HallRentalRequest>>([]));
    }

    private PlatformActorId APractitioner()
    {
        var actor = PlatformActorId.New();
        _profiles.FindByActorAsync(actor, Arg.Any<CancellationToken>()).Returns(PractitionerProfile.Create(actor, "Anna"));
        return actor;
    }

    // Hour 600 ₴, evening (18:00–22:00 on the studio's clock) 800 ₴.
    private void GivenTerms(bool rentable = true, ConfirmationMode confirmation = ConfirmationMode.Manual)
        => _terms.ResolveAsync(_studio.Id, _hall, Arg.Any<CancellationToken>()).Returns(
            RentalTerms.Create(
                _studio.Id, _hall, 60_000, 80_000, RentalTerms.DefaultEveningFrom, RentalTerms.DefaultEveningToMinutes, false,
                confirmation, 24, [], RentalHours.AllDay, rentable, Now));

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private RentHallClient Client()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_tenants);
        services.AddSingleton(_terms);
        services.AddSingleton(new GetOwnPractitionerProfileHandler(_profiles));
        services.AddSingleton(new RequestHallRentalHandler(_requests, _terms, _leases, _availability, _directory, _quota, Substitute.For<IHallRentalRequesterGate>(), new FixedClock(Now)));
        return new RentHallClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }

    [Fact]
    public async Task Quote_PricesTheWindowOnTheStudiosOwnClock_NotOnUtc()
    {
        GivenTerms();

        var quote = await Client().QuoteAsync(new HallWindow(_studio.Id.Value, _hall, Start, 60), CancellationToken.None);

        Assert.Equal(80_000, quote.PriceKopecks);
        Assert.Equal(Start.AddHours(1), quote.EndUtc);
    }

    [Fact]
    public async Task Quote_OfAHallThatHasNoTerms_IsRefusedWithItsCode()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Client().QuoteAsync(new HallWindow(_studio.Id.Value, _hall, Start, 60), CancellationToken.None));

        Assert.Equal("hall_rental.hall_not_rentable", ex.Message);
    }

    [Fact]
    public async Task Quote_OfAHallTheStudioTurnedOff_IsRefusedWithItsCode()
    {
        GivenTerms(rentable: false);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Client().QuoteAsync(new HallWindow(_studio.Id.Value, _hall, Start, 60), CancellationToken.None));

        Assert.Equal("hall_rental.hall_not_rentable", ex.Message);
    }

    [Fact]
    public async Task Quote_ForAStudioThatIsGone_IsRefusedWithItsCode()
    {
        GivenTerms();
        var unknown = TenantId.New();
        _terms.ResolveAsync(unknown, _hall, Arg.Any<CancellationToken>()).Returns(await _terms.ResolveAsync(_studio.Id, _hall, CancellationToken.None));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Client().QuoteAsync(new HallWindow(unknown.Value, _hall, Start, 60), CancellationToken.None));

        Assert.Equal("hall_rental.hall_not_rentable", ex.Message);
    }

    [Fact]
    public async Task Request_IsMadeAsTheSignedInPerson_ForTheWindow_AndUnderManualTermsStaysPending()
    {
        GivenTerms();
        var teacher = APractitioner();
        HallRentalRequest? added = null;
        await _requests.AddAsync(Arg.Do<HallRentalRequest>(r => added = r), Arg.Any<CancellationToken>());

        var outcome = await Client().RequestAsync(teacher, [], new HallWindow(_studio.Id.Value, _hall, Start, 120), CancellationToken.None);

        Assert.False(outcome.Confirmed);
        Assert.NotNull(added);
        Assert.Equal(teacher, added!.RequesterActorId);
        Assert.Equal(_studio.Id, added.TenantId);
        Assert.Equal(Start, added.WindowStartUtc);
        Assert.Equal(Start.AddHours(2), added.WindowEndUtc);
        Assert.Equal(HallRentalStatus.Pending, added.Status);
        Assert.Equal(added.Id.Value, outcome.RequestId);
        await _requests.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Request_ForAStudioThatIsGone_IsRefusedBeforeAnythingIsWritten()
    {
        GivenTerms();
        var unknown = TenantId.New();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Client().RequestAsync(APractitioner(), [], new HallWindow(unknown.Value, _hall, Start, 60), CancellationToken.None));

        Assert.Equal("hall_rental.hall_not_rentable", ex.Message);
        await _requests.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    // #8008 — the sheet is only the way in; the same two doors the search has hold here too.
    [Fact]
    public async Task Request_ByAPersonWithNoPractitionerProfile_IsRefusedBeforeAnythingIsWritten()
    {
        GivenTerms();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Client().RequestAsync(PlatformActorId.New(), [], new HallWindow(_studio.Id.Value, _hall, Start, 60), CancellationToken.None));

        Assert.Equal("hall_search.practitioner_required", ex.Message);
        await _requests.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task Request_ForAHallOfTheRequestersOwnStudio_IsRefusedBeforeAnythingIsWritten()
    {
        GivenTerms();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Client().RequestAsync(APractitioner(), [_studio.Id], new HallWindow(_studio.Id.Value, _hall, Start, 60), CancellationToken.None));

        Assert.Equal("hall_rental.own_hall", ex.Message);
        await _requests.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task Request_ForAHallOfAnotherStudio_IsNotRefusedBecauseOfTheStudiosTheRequesterRuns()
    {
        GivenTerms();

        var outcome = await Client().RequestAsync(
            APractitioner(), [TenantId.New()], new HallWindow(_studio.Id.Value, _hall, Start, 60), CancellationToken.None);

        Assert.False(outcome.Confirmed);
    }

    // #8008 — one Pending request per (hall, window, requester): the second ask is answered with the first, and files nothing.
    [Fact]
    public async Task Request_AskedAgainForTheSameWindow_AnswersWithTheRequestAlreadyPending_AndFilesNoSecond()
    {
        GivenTerms();
        var teacher = APractitioner();
        var window = new HallWindow(_studio.Id.Value, _hall, Start, 60);
        HallRentalRequest? first = null;
        await _requests.AddAsync(Arg.Do<HallRentalRequest>(r => first = r), Arg.Any<CancellationToken>());
        var client = Client();
        var one = await client.RequestAsync(teacher, [], window, CancellationToken.None);
        _requests.FindActiveAsync(_studio.Id, _hall, teacher, Start, Start.AddHours(1), Arg.Any<CancellationToken>()).Returns(first);

        var two = await client.RequestAsync(teacher, [], window, CancellationToken.None);

        Assert.Equal(one.RequestId, two.RequestId);
        Assert.False(two.Confirmed);
        await _requests.Received(1).AddAsync(Arg.Any<HallRentalRequest>(), Arg.Any<CancellationToken>());
        await _requests.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
