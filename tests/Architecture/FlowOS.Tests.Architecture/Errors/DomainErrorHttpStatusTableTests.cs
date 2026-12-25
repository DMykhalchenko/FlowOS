// SPDX-License-Identifier: Apache-2.0
using System.Reflection;
using FlowOS.BuildingBlocks.Application.Errors;

namespace FlowOS.Tests.Architecture.Errors;

// #11443 — HttpStatusFor was a 36-arm switch (complexity 155) at the head of the coverage report's Risk Hotspots; it is a table now.
// A table needs a test that reads every row, not a sample of them: the rows below are the statuses the switch answered, written
// out here independently of the table, so a row dropped, a typo in a status or a code moved to another status turns this red.
public sealed class DomainErrorHttpStatusTableTests
{
    public static TheoryData<string, int> Recorded => new()
    {
        { DomainErrorCodes.Tenant.Suspended, 403 },
        { DomainErrorCodes.Tenant.ContextRequired, 401 },
        { DomainErrorCodes.Tenant.SlugNotFound, 404 },
        { DomainErrorCodes.Tenant.BookingNotOpen, 403 },
        { DomainErrorCodes.Booking.NotFound, 404 },
        { DomainErrorCodes.Crm.ClientNotFound, 404 },
        { DomainErrorCodes.Crm.ClientDuplicate, 409 },
        { DomainErrorCodes.Crm.MergeSameClient, 409 },
        { DomainErrorCodes.Crm.MergeActorsDiffer, 409 },
        { DomainErrorCodes.Crm.MergeSurvivorNotLinked, 409 },
        { DomainErrorCodes.Crm.MergeBlockedIntoActive, 409 },
        { DomainErrorCodes.Crm.ClientAlreadyMerged, 409 },
        { DomainErrorCodes.Schedule.SlotNotFound, 404 },
        { DomainErrorCodes.Membership.NotFound, 404 },
        { DomainErrorCodes.Membership.PlanNotFound, 404 },
        { DomainErrorCodes.Shop.ProductNotFound, 404 },
        { DomainErrorCodes.Shop.OrderNotFound, 404 },
        { DomainErrorCodes.Payment.NotFound, 404 },
        { DomainErrorCodes.Payment.InvalidSignature, 400 },
        { DomainErrorCodes.Payment.LiqPayNotConfigured, 503 },
        { DomainErrorCodes.Payment.StoredMethodNotFound, 404 },
        { DomainErrorCodes.Payment.ConcurrentModification, 409 },
        { DomainErrorCodes.Shop.ConcurrentChange, 409 },
        { DomainErrorCodes.Booking.WaitlistEntryNotFound, 404 },
        { DomainErrorCodes.Practitioner.ProfileNotFound, 404 },
        { DomainErrorCodes.Practitioner.ProfileAlreadyDeleted, 404 },
        { DomainErrorCodes.Practitioner.ProfileDeleted, 404 },
        { DomainErrorCodes.Student.ProfileNotFound, 404 },
        { DomainErrorCodes.Trust.LedgerNotFound, 404 },
        { DomainErrorCodes.Relationships.InterestRequestNotFound, 404 },
        { DomainErrorCodes.Relationships.InvitationNotFound, 404 },
        { DomainErrorCodes.StudioCollaboration.NotAParty, 403 },
        { DomainErrorCodes.StudioCollaboration.NotTheAddressee, 403 },
        { DomainErrorCodes.StudioCollaboration.NotTheInitiator, 403 },
        { DomainErrorCodes.StudioCollaboration.NotTheStudio, 403 },
        { DomainErrorCodes.StudioCollaboration.NotThePausingParty, 403 },
        { DomainErrorCodes.StudioCollaboration.CannotBeOwnStudio, 403 },
        { DomainErrorCodes.DeveloperPlatform.AppNameInvalid, 400 },
        { DomainErrorCodes.DeveloperPlatform.AppNotOwned, 403 },
        { DomainErrorCodes.DeveloperPlatform.ScopesInvalid, 400 },
        { DomainErrorCodes.DeveloperPlatform.VersionPending, 409 },
        { DomainErrorCodes.DeveloperPlatform.VersionNotFound, 404 },
        { DomainErrorCodes.DeveloperPlatform.VersionNotPending, 409 },
        { DomainErrorCodes.DeveloperPlatform.ReportAlreadyDecided, 409 },
        { DomainErrorCodes.DeveloperPlatform.VersionNotPublished, 409 },
        { DomainErrorCodes.DeveloperPlatform.RejectionReasonInvalid, 400 },
        { DomainErrorCodes.DeveloperPlatform.AppPrivate, 403 },
        { DomainErrorCodes.DeveloperPlatform.WebhookUrlInvalid, 400 },
        { DomainErrorCodes.DeveloperPlatform.DeliveryFinished, 409 },
        { DomainErrorCodes.DeveloperPlatform.WebhookKeyMissing, 409 },
        { DomainErrorCodes.DeveloperPlatform.ConsentInvalid, 400 },
        { DomainErrorCodes.DeveloperPlatform.InstallationRevoked, 409 },
        { DomainErrorCodes.DeveloperPlatform.ReviewRequired, 403 },
        { DomainErrorCodes.DeveloperPlatform.DisplayNameInvalid, 400 },
        { DomainErrorCodes.DeveloperPlatform.AccountSuspended, 403 },
        { DomainErrorCodes.DeveloperPlatform.SuspensionKindInvalid, 400 },
        { DomainErrorCodes.DeveloperPlatform.SuspensionReasonInvalid, 400 },
        { DomainErrorCodes.DeveloperPlatform.OperatorReasonInvalid, 400 },
        { DomainErrorCodes.DeveloperPlatform.ReinstatementNeedsOperator, 403 },
        { DomainErrorCodes.DeveloperPlatform.ReinstatementNeedsDeveloper, 403 },
    };

    [Theory]
    [MemberData(nameof(Recorded))]
    public void EveryNamedCode_AnswersItsRecordedStatus(string code, int expected)
    {
        Assert.Equal(expected, DomainErrorLocalizer.HttpStatusFor(code));
    }

    // The default half: a code the table does not name is a refusal of the request itself (422). Walks the whole catalogue, so a code
    // added with a status of its own must be added to the table AND to the rows above, and a code that is not named never drifts.
    [Fact]
    public void EveryOtherCatalogueCode_AnswersTheDefault422()
    {
        var named = Recorded.Select(r => (string)r[0]!).ToHashSet(StringComparer.Ordinal);

        var wrong = CatalogueCodes(typeof(DomainErrorCodes))
            .Where(code => !named.Contains(code) && DomainErrorLocalizer.HttpStatusFor(code) != 422)
            .ToList();

        Assert.Empty(wrong);
    }

    [Theory]
    [InlineData("not.a_code")]
    [InlineData("")]
    public void AnUnknownCode_AnswersTheDefault422(string code)
    {
        Assert.Equal(422, DomainErrorLocalizer.HttpStatusFor(code));
    }

    private static IEnumerable<string> CatalogueCodes(Type type)
    {
        foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy))
        {
            if (field is { IsLiteral: true, FieldType.FullName: "System.String" })
            {
                yield return (string)field.GetRawConstantValue()!;
            }
        }

        foreach (var nested in type.GetNestedTypes(BindingFlags.Public))
        {
            foreach (var code in CatalogueCodes(nested))
            {
                yield return code;
            }
        }
    }
}
