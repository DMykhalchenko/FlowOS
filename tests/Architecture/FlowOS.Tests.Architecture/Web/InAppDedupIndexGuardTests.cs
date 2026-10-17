using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Xunit;

namespace FlowOS.Tests.Architecture.Web;

// #3679/#3692 — the weaker guard, and it is honest about which half it covers.
//
// The in-app "exactly once, ever" rule is enforced by a partial unique INDEX, not by application code:
// the repository's `ExistsForCorrelationAsync` is a fast path that two concurrent requests can both pass
// (#1966). So the test that would actually prove the rule has to insert twice against a real database —
// and it is not here, because ScenarioWorld cannot currently migrate the Notifications context without
// breaking every scenario in that assembly (#3692, measured: reverting the world change made an
// unrelated scenario pass again).
//
// This asserts the index EXISTS, with the shape that makes it work. It cannot catch a subtly wrong
// filter, and it does not prove two inserts collide. What it does catch is the thing most likely to
// happen: someone reads an index with no test next to it and deletes it as unused — the exact failure
// #3685 was written about, one module over.
//
// Model metadata only, no connection: EF builds the model offline, so this stays a unit test.
public sealed class InAppDedupIndexGuardTests
{
    private const string NullsDistinctAnnotation = "Npgsql:NullsDistinct";

    [Fact]
    public void TheInAppCorrelationIndex_ExistsAndIgnoresStatus()
    {
        var index = Assert.Single(
            IndexesOf<NotificationRequest>(),
            i => i.GetDatabaseName() == "ux_notification_requests_inapp_correlation");

        Assert.True(index.IsUnique);

        // The load-bearing detail. Filtered on CHANNEL, never on status: an in-app record is marked Sent
        // the moment it exists, so a `status = 1` filter here would stop deduplicating at exactly the
        // moment the dedup is needed — which is how the old Messenger arrangement worked by accident.
        Assert.Equal($"channel = {(int)NotificationChannel.InApp}", index.GetFilter());
        Assert.DoesNotContain("status", index.GetFilter() ?? string.Empty, StringComparison.OrdinalIgnoreCase);

        Assert.Equal(
            [nameof(NotificationRequest.TenantIdOrNull), nameof(NotificationRequest.RecipientRef),
             nameof(NotificationRequest.CorrelationKey), nameof(NotificationRequest.TemplateKey)],
            index.Properties.Select(p => p.Name));

        // DEC-366 — the tenant may be NULL, and a unique index treats NULLs as distinct, so without this a request with no studio would be
        // deduplicated by nothing. The behavioural proof is NotificationRequestStudioLessTests, on a real PostgreSQL.
        Assert.Equal(false, index.FindAnnotation(NullsDistinctAnnotation)?.Value);
    }

    // The control, and the reason the assertion above is about a DISTINCTION rather than a name: the
    // pre-existing pending-correlation index must keep its status filter. Widening that one to every
    // status would block legitimate resends on Telegram and Email, and a change that "fixed" dedup by
    // doing so would leave this file green if it only looked at the new index.
    [Fact]
    public void ThePendingCorrelationIndex_StillFiltersOnStatus()
    {
        var index = Assert.Single(
            IndexesOf<NotificationRequest>(),
            i => i.GetDatabaseName() == "ux_notification_requests_pending_correlation");

        Assert.True(index.IsUnique);
        Assert.Equal($"status = {(int)NotificationDeliveryStatus.Requested}", index.GetFilter());
        Assert.Equal(false, index.FindAnnotation(NullsDistinctAnnotation)?.Value);
    }

    private static IEnumerable<Microsoft.EntityFrameworkCore.Metadata.IIndex> IndexesOf<TEntity>()
    {
        // Enough of a connection string for the Npgsql provider to build a model, and no more: it is
        // never opened, so no host, database or credential is needed — and a credential-shaped literal here
        // would trip the secret scanner for no reason.
        var options = new DbContextOptionsBuilder<NotificationsDbContext>()
            .UseNpgsql("Host=model-only")
            .Options;

        using var context = new NotificationsDbContext(options);
        // The DESIGN-time model: the runtime one drops provider annotations, and NULLS NOT DISTINCT is one.
        return context.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(TEntity))!.GetIndexes().ToList();
    }
}
