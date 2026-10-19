using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.Events;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Gamification.Domain;

// DEC-154 / DEC-137 — the data export. A platform actor has no CRM record, so what a teacher plan's student earned
// would be invisible to that person's own export unless the event describes it; a client's data is CRM's to report.
public sealed class GamificationPersonalDataTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 10, 19, 12, 0, 0, TimeSpan.Zero);

    private sealed class RecordingWriter : IPersonalDataWriter
    {
        public List<(PersonalDataSubject Subject, string Section, Dictionary<string, string?> Fields)> Records { get; } = [];

        public IPersonalDataRecord About(PersonalDataSubject subject, string section)
        {
            var fields = new Dictionary<string, string?>();
            Records.Add((subject, section, fields));
            return new Record(fields);
        }

        private sealed class Record(Dictionary<string, string?> fields) : IPersonalDataRecord
        {
            public IPersonalDataRecord Field(string name, string? value)
            {
                fields[name] = value;
                return this;
            }

            public IPersonalDataRecord Field(string name, DateTimeOffset value) =>
                Field(name, value.ToString("O", CultureInfo.InvariantCulture));
        }
    }

    [Fact]
    public void AchievementUnlocked_ForAnActor_DescribesItselfInTheActorsExport()
    {
        var actor = PlatformActorId.New();
        var a = Achievement.Create(null, GamificationSubject.OfActor(actor), AchievementType.FirstAttendance);
        a.Unlock("occurrence:1", Now);
        var writer = new RecordingWriter();

        Assert.IsAssignableFrom<ICarriesPersonalData>(Assert.Single(a.DomainEvents)).Describe(writer);

        var record = Assert.Single(writer.Records);
        Assert.Equal(PersonalDataSubject.Actor(actor), record.Subject);
        Assert.Equal("gamification.achievement", record.Section);
        Assert.Equal("FirstAttendance", record.Fields["type"]);
        Assert.Equal(a.Id.Value.ToString(), record.Fields["achievement_id"]);
    }

    [Fact]
    public void PointsAwarded_ForAnActor_DescribesItselfInTheActorsExport()
    {
        var actor = PlatformActorId.New();
        var tx = PointTransaction.Award(null, GamificationSubject.OfActor(actor), 40, "step:7", "r", Now);
        var writer = new RecordingWriter();

        Assert.IsAssignableFrom<ICarriesPersonalData>(Assert.Single(tx.DomainEvents)).Describe(writer);

        var record = Assert.Single(writer.Records);
        Assert.Equal(PersonalDataSubject.Actor(actor), record.Subject);
        Assert.Equal("gamification.points", record.Section);
        Assert.Equal("40", record.Fields["points"]);
        Assert.Equal("step:7", record.Fields["source"]);
    }

    [Fact]
    public void RewardGranted_ForAnActor_DescribesItselfInTheActorsExport()
    {
        var actor = PlatformActorId.New();
        var grant = RewardGrant.Grant(null, GamificationSubject.OfActor(actor), RewardId.New(), 10, "badge:1", Now);
        var writer = new RecordingWriter();

        Assert.IsAssignableFrom<ICarriesPersonalData>(Assert.Single(grant.DomainEvents)).Describe(writer);

        var record = Assert.Single(writer.Records);
        Assert.Equal(PersonalDataSubject.Actor(actor), record.Subject);
        Assert.Equal("gamification.reward_grant", record.Section);
        Assert.Equal("10", record.Fields["points_spent"]);
    }

    [Fact]
    public void TheEventsOfAClient_DescribeNothing_BecauseCrmReportsAStudiosClient()
    {
        var client = GamificationSubject.OfClient(Guid.NewGuid());
        var a = Achievement.Create(Tenant, client, AchievementType.FirstBooking);
        a.Unlock("booking:1", Now);
        var tx = PointTransaction.Award(Tenant, client, 10, "s", "r", Now);
        var grant = RewardGrant.Grant(Tenant, client, RewardId.New(), 5, "g", Now);
        var writer = new RecordingWriter();

        foreach (var evt in a.DomainEvents.Concat(tx.DomainEvents).Concat(grant.DomainEvents))
            Assert.IsAssignableFrom<ICarriesPersonalData>(evt).Describe(writer);

        Assert.Empty(writer.Records);
    }

    // #7397 — a teacher's own rules are that person's data; a studio's name nobody.
    [Fact]
    public void ARuleOfATeacher_DescribesItselfInTheTeachersExport_ForEveryStepOfItsLife()
    {
        var actor = PlatformActorId.New();
        var rule = RewardRule.Create(RewardOwner.Practitioner(actor), RewardTrigger.PlanCompleted, 1, RewardKind.Points, 20, null, Now);
        rule.Update(1, 30, null, Now);
        rule.Deactivate(Now);
        var writer = new RecordingWriter();

        foreach (var e in rule.DomainEvents)
            Assert.IsAssignableFrom<ICarriesPersonalData>(e).Describe(writer);

        Assert.Equal(3, writer.Records.Count);
        Assert.All(writer.Records, r =>
        {
            Assert.Equal(PersonalDataSubject.Actor(actor), r.Subject);
            Assert.Equal("gamification.reward_rule", r.Section);
            Assert.Equal(rule.Id.Value.ToString(), r.Fields["rule_id"]);
            Assert.Equal("PlanCompleted", r.Fields["trigger"]);
            Assert.Equal("Points", r.Fields["kind"]);
        });
        Assert.Contains("created_at", writer.Records[0].Fields.Keys);
        Assert.Contains("updated_at", writer.Records[1].Fields.Keys);
        Assert.Contains("deactivated_at", writer.Records[2].Fields.Keys);
    }

    [Fact]
    public void ARuleOfAStudio_DescribesNobody()
    {
        var rule = RewardRule.Create(RewardOwner.Studio(Tenant), RewardTrigger.PlanCompleted, 1, RewardKind.Points, 20, null, Now);
        var writer = new RecordingWriter();

        Assert.IsAssignableFrom<ICarriesPersonalData>(Assert.Single(rule.DomainEvents)).Describe(writer);

        Assert.Empty(writer.Records);
    }

    [Fact]
    public void ABadgeGivenByARule_DescribesItselfInAnActorsExport_AndItsRevocationToo_ButNotAClients()
    {
        var actor = PlatformActorId.New();
        var badge = BadgeSpec.Create("Lotus", "lotus", null);
        var grant = RewardGrant.GrantBadgeFromRule(null, GamificationSubject.OfActor(actor), RewardRuleId.New(), badge, "completed:1@r", Now);
        grant.Revoke(Now);
        var writer = new RecordingWriter();

        foreach (var e in grant.DomainEvents)
            Assert.IsAssignableFrom<ICarriesPersonalData>(e).Describe(writer);

        Assert.Equal(2, writer.Records.Count);
        Assert.All(writer.Records, r =>
        {
            Assert.Equal(PersonalDataSubject.Actor(actor), r.Subject);
            Assert.Equal("gamification.rule_badge", r.Section);
        });
        Assert.Equal("Lotus", writer.Records[0].Fields["badge"]);
        Assert.Contains("revoked_at", writer.Records[1].Fields.Keys);

        var clientGrant = RewardGrant.GrantBadgeFromRule(Tenant, GamificationSubject.OfClient(Guid.NewGuid()), RewardRuleId.New(), badge, "completed:2@r", Now);
        clientGrant.Revoke(Now);
        var clientWriter = new RecordingWriter();
        foreach (var e in clientGrant.DomainEvents)
            Assert.IsAssignableFrom<ICarriesPersonalData>(e).Describe(clientWriter);
        Assert.Empty(clientWriter.Records);
    }
}
