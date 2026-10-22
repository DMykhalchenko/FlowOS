// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Leasing;
using FlowOS.Web.Practitioner;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-376 — «Створити» of the premises wizard's hall mode. Halls (Scheduling) and terms (Leasing) are two stores, so the terms are checked BEFORE the hall exists:
// a refusal leaves no hall; a quota taken in between leaves a hall without rent; a free quota leaves both. Through the real Leasing handlers and repository (in
// memory); the halls are a list standing in for Scheduling, which also answers IStudioHallDirectory the way production does.
public sealed class PremisesHallCreatorTests : IDisposable
{
    private static readonly TenantId Studio = TenantId.New();

    private readonly ServiceProvider _services;
    private readonly List<Guid> _halls = [];
    private readonly IHostCalendarClient _hallClient = Substitute.For<IHostCalendarClient>();
    private readonly string _database = Guid.NewGuid().ToString();
    private int? _limit = 1;

    public PremisesHallCreatorTests()
    {
        var plan = Substitute.For<IPlanQuotaQuery>();
        plan.LimitAsync(Arg.Any<TenantId>(), QuotaKind.RentableHalls, Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(_limit));
        var directory = Substitute.For<IStudioHallDirectory>();
        directory.ListHallIdsAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<IReadOnlyList<Guid>>([.. _halls]));

        _hallClient.CreateHallAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<int>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                var id = Guid.NewGuid();
                _halls.Add(id);
                return Task.FromResult(id);
            });

        _services = new ServiceCollection()
            .AddDbContext<LeasingDbContext>(o => o.UseInMemoryDatabase(_database))
            .AddScoped<IRentalTermsRepository, RentalTermsRepository>()
            .AddSingleton(plan)
            .AddSingleton(directory)
            .AddSingleton(TimeProvider.System)
            .AddScoped<SetRentalTermsHandler>()
            .AddScoped<GetRentalTermsHandler>()
            .AddScoped<GetRentableHallQuotaHandler>()
            .AddScoped<CheckNewHallRentalTermsHandler>()
            .BuildServiceProvider();
    }

    public void Dispose() => _services.Dispose();

    private RentalTermsClient Terms() => new(_services.GetRequiredService<IServiceScopeFactory>());

    private PremisesHallCreator Creator() => new(_hallClient, Terms(), NullLogger<PremisesHallCreator>.Instance);

    private static RentalTermsForm Form(bool rentable = true, long hour = 30_000, string confirmation = "Manual") => new(
        null, hour, 40_000, new TimeOnly(18, 0), 22 * 60, false, confirmation, 24, [],
        [new RentalDaySpanDto(DayOfWeek.Monday, 8 * 60, 22 * 60)], rentable);

    private Task<PremisesHallResult> CreateAsync(RentalTermsForm terms, string name = "Камерний") =>
        Creator().CreateAsync(Studio, name, 12, null, terms, CancellationToken.None);

    private async Task<int> RentableRowsAsync()
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<LeasingDbContext>().RentalTerms.CountAsync(t => t.TenantId == Studio && t.IsRentable);
    }

    [Fact]
    public async Task TermsThatFailTheirBounds_CreateNoHall_AndNoTerms()
    {
        var result = await CreateAsync(Form(hour: 0));

        Assert.Equal(new PremisesHallResult(PremisesHallOutcome.Refused, null, "rental_terms.rentable_needs_hour_price"), result);
        Assert.Empty(_halls);
        await _hallClient.DidNotReceiveWithAnyArgs().CreateHallAsync(default, default!, default, default, default, default);
        Assert.Equal(0, await RentableRowsAsync());
    }

    [Fact]
    public async Task AnUnknownConfirmation_CreatesNoHall()
    {
        var result = await CreateAsync(Form(confirmation: "Sometimes"));

        Assert.Equal(PremisesHallOutcome.Refused, result.Outcome);
        Assert.Equal("rental_terms.confirmation_invalid", result.Code);
        Assert.Empty(_halls);
    }

    [Fact]
    public async Task AQuotaAlreadyFull_RefusesTheRentableTerms_BeforeTheHallExists()
    {
        _limit = 1;
        Assert.Equal(PremisesHallOutcome.Created, (await CreateAsync(Form(), "Світло")).Outcome);

        var result = await CreateAsync(Form(), "Камерний");

        Assert.Equal(PremisesHallOutcome.Refused, result.Outcome);
        Assert.Equal("platform.quota_exceeded.rentable_halls", result.Code);
        Assert.Single(_halls);
    }

    [Fact]
    public async Task AFullQuota_StillCreatesAHallWithoutRent_WhenThePersonChoosesNoRent()
    {
        _limit = 1;
        await CreateAsync(Form(), "Світло");

        var result = await CreateAsync(Form(rentable: false), "Камерний");

        Assert.Equal(PremisesHallOutcome.Created, result.Outcome);
        Assert.Equal(2, _halls.Count);
        Assert.Equal(1, await RentableRowsAsync());
        var own = await Terms().GetAsync(Studio, result.HallId, CancellationToken.None);
        Assert.False(own!.IsRentable);
    }

    [Fact]
    public async Task AQuotaTakenBetweenTheCheckAndTheSave_LeavesAHallWithoutRent()
    {
        _limit = 1;
        var other = Guid.NewGuid();
        _hallClient.CreateHallAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<int>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(async _ =>
            {
                // Another session's hall is turned on while this one is being created.
                _halls.Add(other);
                await Terms().SaveAsync(Studio, Form() with { HallId = other }, CancellationToken.None);
                var id = Guid.NewGuid();
                _halls.Add(id);
                return id;
            });

        var result = await CreateAsync(Form());

        Assert.Equal(PremisesHallOutcome.CreatedWithoutRent, result.Outcome);
        Assert.Equal("platform.quota_exceeded.rentable_halls", result.Code);
        Assert.NotNull(result.HallId);
        Assert.Contains(result.HallId!.Value, _halls);
        Assert.Null(await Terms().GetAsync(Studio, result.HallId, CancellationToken.None));
        Assert.Equal(1, await RentableRowsAsync());
    }

    // The check is the rule SetRentalTerms applies once the hall exists, asked early — not a second, stricter one.
    [Fact]
    public async Task UnderARentableStudioDefault_TheCheckAgreesWithSave()
    {
        _limit = 1;
        var existing = Guid.NewGuid();
        _halls.Add(existing);
        await Terms().SaveAsync(Studio, Form() with { HallId = null }, CancellationToken.None);

        var result = await CreateAsync(Form(), "Камерний");

        Assert.Equal(PremisesHallOutcome.Created, result.Outcome);
    }

    [Fact]
    public async Task AFaultThatIsNotADomainCode_IsNotDressedAsARefusal()
    {
        var terms = Substitute.For<IRentalTermsClient>();
        terms.CheckForNewHallAsync(default, default!, default).ReturnsForAnyArgs<Task>(_ => throw new InvalidOperationException("A second operation was started on this context instance."));
        var creator = new PremisesHallCreator(_hallClient, terms, NullLogger<PremisesHallCreator>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() => creator.CreateAsync(Studio, "Камерний", 12, null, Form(), CancellationToken.None));
        Assert.Empty(_halls);
    }

    [Fact]
    public async Task AFreeQuota_CreatesTheHallAndItsTerms()
    {
        _limit = 1;

        var result = await CreateAsync(Form());

        Assert.Equal(PremisesHallOutcome.Created, result.Outcome);
        Assert.Null(result.Code);
        Assert.Single(_halls);
        var saved = await Terms().GetAsync(Studio, result.HallId, CancellationToken.None);
        Assert.True(saved!.IsOwnRow);
        Assert.True(saved.IsRentable);
        Assert.Equal(30_000, saved.HourPriceKopecks);
    }

    [Fact]
    public async Task AProStudio_HasNoLimitToHit()
    {
        _limit = null;
        await CreateAsync(Form(), "Один");
        await CreateAsync(Form(), "Два");

        var result = await CreateAsync(Form(), "Три");

        Assert.Equal(PremisesHallOutcome.Created, result.Outcome);
        Assert.Equal(3, await RentableRowsAsync());
    }

    [Fact]
    public async Task ThePhoto_IsUploadedOnlyOnceTheTermsAreAccepted()
    {
        var photo = new CroppedImage([1, 2, 3], "image/jpeg", "hall.jpg");

        var refused = await Creator().CreateAsync(Studio, "Камерний", 12, photo, Form(hour: 0), CancellationToken.None);

        Assert.Equal(PremisesHallOutcome.Refused, refused.Outcome);
        await _hallClient.DidNotReceiveWithAnyArgs().UploadHallPhotoAsync(default, default!, default!, default);
    }
}
