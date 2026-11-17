using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Audit;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

public sealed class OperatorAuditEntryTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 21, 12, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Operator = PlatformActorId.New();

    [Fact]
    public void RecordChange_CarriesTheOperatorsActorIdAndTheSubject()
    {
        var studio = Guid.NewGuid();

        var entry = OperatorAuditEntry.RecordChange(
            Operator, OperatorAuditActions.TenantsSuspend, OperatorAuditSubjectKind.Studio, studio, studio,
            "non-payment", "corr-1", Now);

        Assert.Equal(Operator, entry.ActorId);
        Assert.Equal(OperatorAuditActions.TenantsSuspend, entry.Action);
        Assert.Equal(OperatorAuditSubjectKind.Studio, entry.SubjectKind);
        Assert.Equal(studio, entry.SubjectId);
        Assert.Equal(studio, entry.SubjectStudioId);
        Assert.Equal("non-payment", entry.Reason);
        Assert.Equal("corr-1", entry.CorrelationId);
        Assert.Equal(Now, entry.OccurredAtUtc);
        Assert.Null(entry.LegacyActor);
        Assert.Null(entry.SearchTerm);
    }

    // DEC-306 / D34-A2 — «було → стало».
    [Fact]
    public void RecordChange_KeepsTheBeforeAndAfterOfEachField()
    {
        var studio = Guid.NewGuid();

        var entry = OperatorAuditEntry.RecordChange(
            Operator, OperatorAuditActions.TenantsActivate, OperatorAuditSubjectKind.Studio, studio, studio, "paid on the 15th", null, Now,
            changes: [new(OperatorAuditFields.TenantStatus, "Suspended", "Active")]);

        var change = Assert.Single(entry.Changes);
        Assert.Equal((OperatorAuditFields.TenantStatus, "Suspended", "Active"), (change.Field, change.Before, change.After));
    }

    [Fact]
    public void RecordChange_WithoutChanges_HasNone()
    {
        var entry = OperatorAuditEntry.RecordChange(
            Operator, OperatorAuditActions.TenantsSuspend, OperatorAuditSubjectKind.Studio, Guid.NewGuid(), null, "x", null, Now);

        Assert.Empty(entry.Changes);
    }

    // The registry of fields is what keeps a student's data out of the trail: a name it does not hold is refused, not stored.
    [Theory]
    [InlineData("student.phone")]
    [InlineData("client.name")]
    [InlineData("")]
    public void RecordChange_RefusesAFieldTheRegistryDoesNotName(string field)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => OperatorAuditEntry.RecordChange(
            Operator, OperatorAuditActions.TenantsSuspend, OperatorAuditSubjectKind.Studio, Guid.NewGuid(), null, "x", null, Now,
            changes: [new(field, "a", "b")]));

        Assert.Equal("platform.audit_field_unknown", ex.Message);
    }

    [Fact]
    public void RecordChange_ShortensAValueAndTreatsBlankAsNone()
    {
        var entry = OperatorAuditEntry.RecordChange(
            Operator, OperatorAuditActions.UsersLock, OperatorAuditSubjectKind.User, Guid.NewGuid(), null, "x", null, Now,
            changes: [new(OperatorAuditFields.UserLocked, "  ", new string('x', 500))]);

        var change = Assert.Single(entry.Changes);
        Assert.Null(change.Before);
        Assert.Equal(OperatorAuditFieldChange.MaxValueLength, change.After!.Length);
    }

    [Fact]
    public void EveryFieldOfTheRegistry_IsAKeyTheTrailCanLabel()
    {
        Assert.All(OperatorAuditFields.All, field => Assert.Matches(@"^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)+$", field));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("Suspended")]
    [InlineData("platform")]
    [InlineData("platform.Tenants.suspend")]
    [InlineData("platform..suspend")]
    public void RecordChange_RefusesAnActionThatIsNotADotNamespacedKey(string action)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => OperatorAuditEntry.RecordChange(
            Operator, action, OperatorAuditSubjectKind.Studio, Guid.NewGuid(), null, "x", null, Now));

        Assert.Equal("platform.audit_action_invalid", ex.Message);
    }

    [Fact]
    public void RecordChange_TrimsTheReason()
    {
        var padded = OperatorAuditEntry.RecordChange(
            Operator, OperatorAuditActions.LegalPublish, OperatorAuditSubjectKind.LegalDocument, Guid.NewGuid(), null, "  typo fix ", null, Now);

        Assert.Equal("typo fix", padded.Reason);
    }

    // DEC-306: a changing entry with no reason is refused, whatever the caller's own checks were.
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void RecordChange_WithoutAReason_IsRefused(string reason)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => OperatorAuditEntry.RecordChange(
            Operator, OperatorAuditActions.LegalPublish, OperatorAuditSubjectKind.LegalDocument, Guid.NewGuid(), null, reason, null, Now));

        Assert.Equal("platform.audit_reason_required", ex.Message);
    }

    [Fact]
    public void RecordSearch_StoresTheTermMasked_NeverTheRawTerm()
    {
        var entry = OperatorAuditEntry.RecordSearch(Operator, OperatorAuditActions.UsersLookup, "+380671234512", null, Now);

        Assert.Equal("+38***12", entry.SearchTerm);
        Assert.DoesNotContain("6712", entry.SearchTerm);
        Assert.Null(entry.SubjectId);
        Assert.Null(entry.SubjectKind);
    }

    [Fact]
    public void RecordSearch_RefusesAnEmptyTerm()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            OperatorAuditEntry.RecordSearch(Operator, OperatorAuditActions.UsersLookup, "  ", null, Now));

        Assert.Equal("platform.audit_search_term_required", ex.Message);
    }

    [Theory]
    [InlineData("anna", "a***")]
    [InlineData("a@b.co", "a***")]
    [InlineData("1234567", "1***")]
    public void Mask_ShowsOnlyTheFirstCharacterOfAShortTerm(string term, string expected)
        => Assert.Equal(expected, SearchTermMask.Mask(term));

    [Fact]
    public void Mask_NeverExceedsTheColumnCap_ForAVeryLongTerm()
        => Assert.True(SearchTermMask.Mask(new string('x', 500)).Length <= OperatorAuditEntry.MaxSearchTermLength);

    [Fact]
    public void RecordMigrated_KeepsTheOriginalActorString_UnderTheLegacySentinel()
    {
        var studio = Guid.NewGuid();

        var entry = OperatorAuditEntry.RecordMigrated(
            OperatorAuditEntry.LegacyOperator, "old-admin@example.test", OperatorAuditActions.TenantsSuspend, studio, "x", Now);

        Assert.Equal(OperatorAuditEntry.LegacyOperator, entry.ActorId);
        Assert.Equal("old-admin@example.test", entry.LegacyActor);
        Assert.Equal(studio, entry.SubjectStudioId);
    }

    [Fact]
    public void TheTwoSentinelsAreDistinct_AndNeitherIsARandomOperatorId()
    {
        Assert.NotEqual(OperatorAuditEntry.LegacyOperator, OperatorAuditEntry.SystemActor);
        Assert.NotEqual(OperatorAuditEntry.LegacyOperator, Operator);
        Assert.NotEqual(OperatorAuditEntry.SystemActor, Operator);
    }

    [Fact]
    public void RecordRetentionSweep_IsAttributedToTheSystemNotToAPerson()
    {
        var entry = OperatorAuditEntry.RecordRetentionSweep(3, Now.AddDays(-730), Now);

        Assert.Equal(OperatorAuditEntry.SystemActor, entry.ActorId);
        Assert.Equal(OperatorAuditActions.RetentionSweep, entry.Action);
        Assert.Contains("3", entry.Reason);
    }

    [Fact]
    public void TheEntryExposesNoMutator()
    {
        var setters = typeof(OperatorAuditEntry).GetProperties()
            .Where(p => p.SetMethod is { IsPublic: true })
            .Select(p => p.Name)
            .ToList();

        Assert.Empty(setters);
    }
}
