// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// Survivors of the second Stryker.NET pass: MarkNoShow's event and return value, and what AttendanceMarked tells an export.
public sealed class AttendanceRecordEventGapTests
{
    private static readonly DateTimeOffset Floor = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void MarkNoShow_ReturnsTrueOnce_AndRaisesOneAttendanceMarkedForTheNoShow()
    {
        var tenant = TenantId.New();
        var booking = BookingId.New();
        var client = new ClientId(Guid.NewGuid());
        var record = AttendanceRecord.Create(tenant, booking, client);

        Assert.True(record.MarkNoShow());
        Assert.False(record.MarkNoShow());

        var raised = Assert.Single(record.DomainEvents.OfType<AttendanceMarked>());
        Assert.Equal(AttendanceStatus.NoShow, raised.Status);
        Assert.Equal(tenant, raised.TenantId);
        Assert.Equal(record.Id, raised.AttendanceId);
        Assert.Equal(booking, raised.BookingId);
        Assert.Equal(client, raised.ClientId);
        Assert.True(raised.OccurredAtUtc > Floor);
    }

    [Fact]
    public void MarkPresent_RaisesAttendanceMarkedForThePresence_WithEveryField()
    {
        var tenant = TenantId.New();
        var booking = BookingId.New();
        var client = new ClientId(Guid.NewGuid());
        var record = AttendanceRecord.Create(tenant, booking, client);

        record.MarkPresent();

        var raised = Assert.Single(record.DomainEvents.OfType<AttendanceMarked>());
        Assert.Equal(AttendanceStatus.Present, raised.Status);
        Assert.Equal(tenant, raised.TenantId);
        Assert.Equal(record.Id, raised.AttendanceId);
        Assert.Equal(booking, raised.BookingId);
        Assert.True(raised.OccurredAtUtc > Floor);
    }

    [Fact]
    public void AttendanceMarked_DescribesTheClientsRecord_WithBookingStatusAndInstant()
    {
        var tenant = TenantId.New();
        var client = new ClientId(Guid.NewGuid());
        var booking = new BookingId(Guid.NewGuid());
        var at = new DateTimeOffset(2026, 10, 26, 10, 30, 0, TimeSpan.Zero);
        var evt = new AttendanceMarked(tenant, AttendanceId.New(), booking, client, at, AttendanceStatus.NoShow);
        var recorder = new Recorder();

        evt.Describe(recorder);

        Assert.Equal(PersonalDataSubjectKind.Client, recorder.Subject.Kind);
        Assert.Equal(client.Value, recorder.Subject.Id);
        Assert.Equal(tenant, recorder.Subject.TenantId);
        Assert.Equal("attendance.attendance_record", recorder.Section);
        Assert.Equal(booking.Value.ToString(), recorder.Fields["booking_id"]);
        Assert.Equal("NoShow", recorder.Fields["status"]);
        Assert.Equal(at.ToString("O"), recorder.Fields["occurred_at"]);
        Assert.Equal(3, recorder.Fields.Count);
    }

    private sealed class Recorder : IPersonalDataWriter, IPersonalDataRecord
    {
        public PersonalDataSubject Subject { get; private set; }
        public string Section { get; private set; } = string.Empty;
        public Dictionary<string, string?> Fields { get; } = new(StringComparer.Ordinal);

        public IPersonalDataRecord About(PersonalDataSubject subject, string section)
        {
            Subject = subject;
            Section = section;
            return this;
        }

        public IPersonalDataRecord Field(string name, string? value)
        {
            Fields[name] = value;
            return this;
        }

        public IPersonalDataRecord Field(string name, DateTimeOffset value) => Field(name, value.ToString("O"));
    }
}
