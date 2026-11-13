using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Gamification.Domain;

// #7398 — one attended class as Gamification records it: the owner is the class's, the subject must pair with it, and a correction voids
// and reinstates rather than deletes.
public sealed class AttendedVisitTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 13, 9, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly RewardOwner Studio = RewardOwner.Studio(Tenant);
    private static readonly PlatformActorId TeacherId = PlatformActorId.New();
    private static readonly RewardOwner Teacher = RewardOwner.Practitioner(TeacherId);
    private static readonly GamificationSubject Client = GamificationSubject.OfClient(Guid.NewGuid());
    private static readonly GamificationSubject Student = GamificationSubject.OfActor(PlatformActorId.New());

    private static string KeyOf(Action act) => Assert.Throws<InvalidOperationException>(act).Message;

    [Fact]
    public void AStudiosClassVisitedByItsClient_CarriesTheStudiosTenant_AndTheOccurrenceSource()
    {
        var occurrence = Guid.NewGuid();

        var visit = AttendedVisit.Record(Studio, Client, occurrence, Now.AddHours(-2), Now);

        Assert.Equal(Tenant, visit.TenantId);
        Assert.Equal(Studio, visit.Owner);
        Assert.Equal(Client, visit.Subject);
        Assert.Equal(Now.AddHours(-2), visit.AttendedAt);
        Assert.Equal($"occurrence:{occurrence}:{Client.Id}", visit.Source);
        Assert.False(visit.IsVoided);
    }

    [Fact]
    public void ATeachersClassVisitedByAPerson_HasNoTenant()
    {
        var visit = AttendedVisit.Record(Teacher, Student, Guid.NewGuid(), Now, Now);

        Assert.Null(visit.TenantId);
    }

    [Fact]
    public void ASubjectThatDoesNotPairWithTheOwner_IsRefused()
    {
        Assert.Equal("gamification.subject_tenant_mismatch", KeyOf(() => AttendedVisit.Record(Studio, Student, Guid.NewGuid(), Now, Now)));
        Assert.Equal("gamification.subject_tenant_mismatch", KeyOf(() => AttendedVisit.Record(Teacher, Client, Guid.NewGuid(), Now, Now)));
    }

    [Fact]
    public void AVisitWithNoOwnerOrNoClass_IsRefused()
    {
        Assert.Equal("gamification.visit_owner_required", KeyOf(() => AttendedVisit.Record(default, Client, Guid.NewGuid(), Now, Now)));
        Assert.Equal("gamification.visit_occurrence_required", KeyOf(() => AttendedVisit.Record(Studio, Client, Guid.Empty, Now, Now)));
    }

    [Fact]
    public void AVoidedVisit_IsReinstated_AndEachStepHappensOnce()
    {
        var visit = AttendedVisit.Record(Studio, Client, Guid.NewGuid(), Now, Now);

        Assert.True(visit.Void(Now));
        Assert.False(visit.Void(Now.AddMinutes(1)));
        Assert.True(visit.IsVoided);
        Assert.Equal(Now, visit.VoidedAt);

        Assert.True(visit.Reinstate());
        Assert.False(visit.Reinstate());
        Assert.False(visit.IsVoided);
    }

    [Fact]
    public void AMerge_MovesThePersonsVisitAndTheirOwnClass_ButNeverAClientOrAStudioSharingTheGuid()
    {
        var retired = PlatformActorId.New();
        var survivor = PlatformActorId.New();
        var asStudent = AttendedVisit.Record(Teacher, GamificationSubject.OfActor(retired), Guid.NewGuid(), Now, Now);
        var toTheirClass = AttendedVisit.Record(RewardOwner.Practitioner(retired), Student, Guid.NewGuid(), Now, Now);
        var sameGuidClient = AttendedVisit.Record(
            RewardOwner.Studio(new TenantId(retired.Value)), GamificationSubject.OfClient(retired.Value), Guid.NewGuid(), Now, Now);

        Assert.True(asStudent.MoveSubjectOnMerge(retired, survivor));
        Assert.Equal(GamificationSubject.OfActor(survivor), asStudent.Subject);
        Assert.Equal(AttendedVisit.SourceOf(asStudent.OccurrenceId, GamificationSubject.OfActor(survivor)), asStudent.Source);
        Assert.True(toTheirClass.MoveOwnerOnMerge(retired, survivor));
        Assert.Equal(RewardOwner.Practitioner(survivor), toTheirClass.Owner);
        Assert.False(sameGuidClient.MoveSubjectOnMerge(retired, survivor));
        Assert.False(sameGuidClient.MoveOwnerOnMerge(retired, survivor));
    }
}
