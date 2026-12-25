// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Relationships.Domain;

// #7464 / DEC-270 — the aggregates of demand are taken by the database: GROUP BY … HAVING count >= the shared threshold, against REAL tables
// of both schemas, because the threshold, the Active-client rule and the cross-schema join are SQL.
[Trait("Category", "RequiresContainer")]
[Collection(RelationshipsPostgresCollection.Name)]
public sealed class SpaceDemandReaderTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string Kyiv = "Europe/Kyiv";
    private static readonly TenantId Space = TenantId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"relationships_demand_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var relationships = new RelationshipsDbContext(RelationshipsOptions());
        await relationships.Database.MigrateAsync();
        await using var crm = new CrmDbContext(CrmOptions());
        await crm.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<RelationshipsDbContext> RelationshipsOptions() =>
        new DbContextOptionsBuilder<RelationshipsDbContext>().UseNpgsql(_connectionString).Options;

    private DbContextOptions<CrmDbContext> CrmOptions() =>
        new DbContextOptionsBuilder<CrmDbContext>().UseNpgsql(_connectionString).Options;

    // 2026-12-08 is a Tuesday; 16:00 UTC is 18:00 in Kyiv.
    private static DateTimeOffset TuesdayEvening(int minute = 0) => new(2026, 12, 8, 16, minute, 0, TimeSpan.Zero);

    private async Task AddRequestsAsync(int students, TenantId? space = null, SessionFormat format = SessionFormat.Group, bool withdraw = false)
    {
        await using var db = new RelationshipsDbContext(RelationshipsOptions());
        var now = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        for (var i = 0; i < students; i++)
        {
            var request = SessionInterestRequest.Request(
                PlatformActorId.New(), Teacher, new RequestedWindow(TuesdayEvening(i * 10)), new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), format, null, space ?? Space, now);
            if (withdraw)
                request.Withdraw(now);
            db.SessionInterestRequests.Add(request);
        }

        await db.SaveChangesAsync();
    }

    private async Task AddStudentAsync(string[] disciplines, Action<Client>? tweak = null, TenantId? space = null)
    {
        var actor = PlatformActorId.New();
        await using (var rel = new RelationshipsDbContext(RelationshipsOptions()))
        {
            var profile = StudentProfile.Provision(actor, "Student");
            profile.SetDisciplinePreferences(disciplines);
            rel.StudentProfiles.Add(profile);
            await rel.SaveChangesAsync();
        }

        await using var crm = new CrmDbContext(CrmOptions());
        var client = Client.CreateLinked(space ?? Space, actor, $"{Guid.NewGuid():N}@example.com", "Student");
        crm.Clients.Add(client);
        tweak?.Invoke(client);
        await crm.SaveChangesAsync();
    }

    private async Task<IReadOnlyList<SessionRequestDemandRow>> RequestGroupsAsync()
    {
        await using var db = new RelationshipsDbContext(RelationshipsOptions());
        await using var crm = new CrmDbContext(CrmOptions());
        return await Reader(db, crm).GetSessionRequestGroupsAsync(Space, Kyiv, CancellationToken.None);
    }

    private async Task<IReadOnlyList<DisciplineInterestRow>> InterestAsync()
    {
        await using var db = new RelationshipsDbContext(RelationshipsOptions());
        await using var crm = new CrmDbContext(CrmOptions());
        return await Reader(db, crm).GetDisciplineInterestGroupsAsync(Space, CancellationToken.None);
    }

    // The REAL CRM answer to «who are the space's students» — the contract, not a copy of CRM's status ordinal.
    private static EfSpaceDemandReader Reader(RelationshipsDbContext db, CrmDbContext crm) =>
        new(db, new SpaceActiveLinkedStudents(new ClientRepository(crm)), new TaxonomyStub());

    private sealed class TaxonomyStub : IDisciplineTaxonomyReader
    {
        public bool TryGetElement(string disciplineName, out string element)
        {
            element = "Water";
            return true;
        }

        public IReadOnlyList<DisciplineTaxonomyEntry> GetAll() =>
        [
            new("yoga", "Wood"),
            new("Art Therapy", "Water", Confidential: true),
        ];
    }

    [Fact]
    public async Task SessionRequests_AGroupOfTwoIsAbsent()
    {
        await AddRequestsAsync(2);

        Assert.Empty(await RequestGroupsAsync());
    }

    [Fact]
    public async Task SessionRequests_AGroupOfThreeIsReturned_ByWeekdayHourAndFormatInTheSpacesZone()
    {
        await AddRequestsAsync(3);

        var group = Assert.Single(await RequestGroupsAsync());
        Assert.Equal(DayOfWeek.Tuesday, group.Day);
        Assert.Equal(18, group.Hour);
        Assert.Equal(SessionFormat.Group, group.Format);
        Assert.Equal(3, group.People);
    }

    [Fact]
    public async Task SessionRequests_OtherSpacesAndResolvedRequestsDoNotCount()
    {
        await AddRequestsAsync(2);
        await AddRequestsAsync(5, space: TenantId.New());
        await AddRequestsAsync(1, withdraw: true);

        Assert.Empty(await RequestGroupsAsync());
    }

    [Fact]
    public async Task DisciplineInterest_AGroupOfTwoIsAbsent_AndThreeIsReturned()
    {
        await AddStudentAsync(["yoga"]);
        await AddStudentAsync(["yoga"]);
        Assert.Empty(await InterestAsync());

        await AddStudentAsync(["yoga", "pilates"]);

        var row = Assert.Single(await InterestAsync());
        Assert.Equal("yoga", row.Discipline);
        Assert.Equal(3, row.People);
    }

    [Fact]
    public async Task DisciplineInterest_CountsAnyDisciplineTheStudentsDeclared()
    {
        for (var i = 0; i < 3; i++)
            await AddStudentAsync(["a-discipline-the-space-does-not-teach"]);

        Assert.Equal("a-discipline-the-space-does-not-teach", Assert.Single(await InterestAsync()).Discipline);
    }

    [Fact]
    public async Task DisciplineInterest_BlockedAndInactiveClientsDoNotCount()
    {
        await AddStudentAsync(["yoga"]);
        await AddStudentAsync(["yoga"]);
        await AddStudentAsync(["yoga"], c => c.Block());
        await AddStudentAsync(["yoga"], c => c.Inactivate());

        Assert.Empty(await InterestAsync());
    }

    [Fact]
    public async Task DisciplineInterest_ConfidentialDisciplineIsNeverCounted_WhateverTheGroupSize()
    {
        for (var i = 0; i < 5; i++)
            await AddStudentAsync(["art therapy"]);

        Assert.Empty(await InterestAsync());
    }

    [Fact]
    public async Task DisciplineInterest_AConfidentialDisciplineDoesNotHideAnOrdinaryOneOfTheSameStudent()
    {
        for (var i = 0; i < 3; i++)
            await AddStudentAsync(["Art Therapy", "yoga"]);

        Assert.Equal("yoga", Assert.Single(await InterestAsync()).Discipline);
    }

    [Fact]
    public async Task DisciplineInterest_StudentsOfAnotherSpaceDoNotCount()
    {
        await AddStudentAsync(["yoga"]);
        await AddStudentAsync(["yoga"]);
        await AddStudentAsync(["yoga"], space: TenantId.New());

        Assert.Empty(await InterestAsync());
    }
}
