// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Compliance.Domain.Aggregates;
using FlowOS.Modules.Compliance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Compliance.Domain;

public sealed class ContactDisclosureTests
{
    private static TenantId ATenant() => TenantId.New();
    private static PlatformActorId AnActor() => PlatformActorId.New();

    [Fact]
    public void Record_CarriesTenantViewerAndSubject()
    {
        var tenant = ATenant();
        var viewer = AnActor();
        var subject = DisclosedSubjectRef.ForPayment(Guid.NewGuid());

        var disclosure = ContactDisclosure.Record(tenant, viewer, subject);

        Assert.Equal(tenant, disclosure.TenantId);
        Assert.Equal(viewer, disclosure.ViewerActorId);
        Assert.Equal(subject, disclosure.Subject);
    }

    [Fact]
    public void Record_NeverKeysOnAClient()
    {
        // Deferred Controls rule #3 — the record keys on the viewer + subject + tenant, never on the
        // client whose contact was shown, so erasing the subject leaves the fact of the disclosure
        // intact. Asserted structurally: ContactDisclosure has no member that could carry a client id.
        var members = typeof(ContactDisclosure).GetProperties();
        Assert.DoesNotContain(members, m => m.Name.Contains("Client", StringComparison.Ordinal));
    }

    [Fact]
    public void Record_StampsDisclosedAtNow()
    {
        var before = DateTimeOffset.UtcNow;
        var disclosure = ContactDisclosure.Record(ATenant(), AnActor(), DisclosedSubjectRef.ForScheduleSlot(Guid.NewGuid()));
        var after = DateTimeOffset.UtcNow;

        Assert.InRange(disclosure.DisclosedAt, before, after);
    }

    [Fact]
    public void ForScheduleSlot_And_ForPayment_ProduceDistinctKinds()
    {
        var id = Guid.NewGuid();
        var slot = DisclosedSubjectRef.ForScheduleSlot(id);
        var payment = DisclosedSubjectRef.ForPayment(id);

        Assert.Equal(DisclosedSubjectKind.ScheduleSlot, slot.Kind);
        Assert.Equal(DisclosedSubjectKind.Payment, payment.Kind);
        Assert.NotEqual(slot, payment);
    }
}
