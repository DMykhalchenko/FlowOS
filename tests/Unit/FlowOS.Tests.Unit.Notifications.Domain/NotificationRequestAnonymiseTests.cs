// SPDX-License-Identifier: Apache-2.0
using System.Collections.Immutable;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

// #8685, data-retention.md → Notifications ruling: anonymise in place, one placeholder per row.
public sealed class NotificationRequestAnonymiseTests
{
    private static readonly Guid Person = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 10, 29, 12, 0, 0, TimeSpan.Zero);

    private static NotificationRequest Request(NotificationChannel channel, string correlation = "booking-1", TenantId? tenant = null) =>
        NotificationRequest.Create(
            tenant ?? TenantId.New(), channel, "booking.host_notified", $"actor:{Person}", correlation,
            channelConfigured: true, duplicateRequest: false,
            parameters: ImmutableDictionary<string, string>.Empty.Add("Name", "Олена Коваль").Add("Note", "алергія на лате"));

    private static NotificationRequest Sent(NotificationChannel channel = NotificationChannel.Email)
    {
        var request = Request(channel);
        request.MarkSent("a1", "provider-msg-1", Now);
        return request;
    }

    [Fact]
    public void Anonymise_ASentRow_GetsItsOwnPlaceholder_AndLosesEverythingThatNamesAPerson()
    {
        var request = Sent();

        Assert.True(request.Anonymise());

        Assert.Equal($"erased:{request.Id.Value}", request.RecipientRef);
        Assert.Empty(request.Parameters);
        Assert.Null(request.ProviderMessageId);
        Assert.Equal(NotificationDeliveryStatus.Sent, request.Status);
        Assert.Equal(Now, request.DeliveredAtUtc);
        Assert.Equal("booking.host_notified", request.TemplateKey);
    }

    [Fact]
    public void Anonymise_TwoRowsOfOneFanOut_GetDifferentPlaceholders()
    {
        var first = Sent();
        var second = Sent();

        first.Anonymise();
        second.Anonymise();

        Assert.NotEqual(first.RecipientRef, second.RecipientRef);
    }

    [Fact]
    public void Anonymise_IsIdempotent()
    {
        var request = Sent();
        request.Anonymise();
        var placeholder = request.RecipientRef;

        Assert.False(request.Anonymise());

        Assert.Equal(placeholder, request.RecipientRef);
    }

    // A pending deletion confirmation needs the address it carries; erasing it now would fail the very mail
    // the erasure's own request asked for.
    [Fact]
    public void Anonymise_ARowStillAwaitingDelivery_IsLeftAlone()
    {
        var request = Request(NotificationChannel.Email);

        Assert.True(request.IsDeliveryInFlight);
        Assert.False(request.Anonymise());
        Assert.Equal($"actor:{Person}", request.RecipientRef);
        Assert.Equal(2, request.Parameters.Count);
    }

    [Fact]
    public void Anonymise_AFailedRowThatWillRetry_IsLeftAlone()
    {
        var request = Request(NotificationChannel.Email);
        request.MarkFailed("a1", "smtp_timeout", Now, willRetry: true);

        Assert.False(request.Anonymise());
    }

    [Fact]
    public void Anonymise_AFailedRowThatWillNotRetry_IsAnonymised()
    {
        var request = Request(NotificationChannel.Email);
        request.MarkFailed("a1", "smtp_rejected", Now, willRetry: false);

        Assert.True(request.Anonymise());
        Assert.Equal("smtp_rejected", request.FailureCode);
    }

    // The row IS the notification: no dispatcher will ever read it, so waiting for a delivery would leave an unread
    // one to the erased person for ever.
    [Fact]
    public void Anonymise_AnInAppRowStillRequested_IsAnonymised()
    {
        var request = Request(NotificationChannel.InApp);

        Assert.False(request.IsDeliveryInFlight);
        Assert.True(request.Anonymise());
    }
}

// #8685 - the erasure of a SUBJECT (a CRM client): a row addressed to the host loses the client's name and notes.
public sealed class NotificationRequestScrubSubjectTests
{
    private static readonly Guid Client = Guid.NewGuid();

    private static NotificationRequest AboutClient(Guid? client = null, string channel = "x") =>
        NotificationRequest.Create(
            TenantId.New(), NotificationChannel.Email, "booking.host_notified", $"actor:{Guid.NewGuid()}", "booking-1", true, false,
            parameters: ImmutableDictionary<string, string>.Empty
                .Add("Name", "Олена Коваль").Add("Note", "алергія").Add("ClassName", "Йога")
                .Add(NotificationParameterKeys.SubjectClientId, (client ?? Client).ToString()));

    [Fact]
    public void ScrubSubject_ReplacesTheNameWithADash_DropsTheNoteAndTheMarker_KeepsTheRest()
    {
        var request = AboutClient();
        var recipient = request.RecipientRef;

        Assert.True(request.ScrubSubject(Client));

        Assert.Equal("—", request.Parameters["Name"]);
        Assert.Equal("Йога", request.Parameters["ClassName"]);
        Assert.DoesNotContain("Note", request.Parameters.Keys);
        Assert.DoesNotContain(NotificationParameterKeys.SubjectClientId, request.Parameters.Keys);
        Assert.Equal(recipient, request.RecipientRef);
    }

    [Fact]
    public void ScrubSubject_IsIdempotent()
    {
        var request = AboutClient();
        request.ScrubSubject(Client);

        Assert.False(request.ScrubSubject(Client));
        Assert.Equal("—", request.Parameters["Name"]);
    }

    [Fact]
    public void ScrubSubject_ARowAboutSomeoneElse_IsUntouched()
    {
        var request = AboutClient(Guid.NewGuid());

        Assert.False(request.ScrubSubject(Client));
        Assert.Equal("Олена Коваль", request.Parameters["Name"]);
    }

    [Fact]
    public void ScrubSubject_ARowThatNamesNoSubject_IsUntouched()
    {
        var request = NotificationRequest.Create(
            TenantId.New(), NotificationChannel.Email, "booking.host_notified", $"actor:{Guid.NewGuid()}", "b", true, false,
            parameters: ImmutableDictionary<string, string>.Empty.Add("Name", "Олена"));

        Assert.False(request.ScrubSubject(Client));
        Assert.Equal("Олена", request.Parameters["Name"]);
    }
}
