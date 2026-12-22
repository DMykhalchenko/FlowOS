// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Booking;

namespace FlowOS.Tests.Component;

// What the server says to the leader of a class in another space: a test sets the refusal, the leader's own people and the outcome of the booking.
// The default has nobody to add and no refusal, which is what a viewer who is not a leader never reaches.
internal sealed class FakeLeaderAddClient(
    string? refusal = null, IReadOnlyList<LeaderAddStudent>? students = null, string spaceName = "Простір Дихання", int seatsLeft = 3, bool phoneAllowed = true) : ILeaderAddClient
{
    public int RefusalCalls { get; private set; }
    public List<Guid> AddedStudents { get; } = [];
    public (string? Name, string? Phone)? AddedByPhone { get; private set; }
    public IReadOnlyList<LeaderAddLine>? StudentLines { get; set; }
    public string? PhoneRefusal { get; set; }
    public List<(Guid RequestId, PlatformActorId Student)> AddedRequesters { get; } = [];
    public LeaderAddLine? RequesterLine { get; set; }

    public Task<string?> GetRefusalAsync(Guid slotId, PlatformActorId caller, CancellationToken cancellationToken)
    {
        RefusalCalls++;
        return Task.FromResult(refusal);
    }

    public Task<LeaderAddOptions> GetOptionsAsync(Guid slotId, PlatformActorId caller, string? search, CancellationToken cancellationToken)
        => Task.FromResult(refusal is null ? new LeaderAddOptions(null, spaceName, seatsLeft, students ?? [], phoneAllowed) : LeaderAddOptions.Refused(refusal));

    public Task<LeaderAddResult> AddStudentsAsync(Guid slotId, PlatformActorId caller, IReadOnlyCollection<Guid> studentActorIds, CancellationToken cancellationToken)
    {
        AddedStudents.AddRange(studentActorIds);
        return Task.FromResult(new LeaderAddResult(null, StudentLines
            ?? [.. studentActorIds.Select(id => new LeaderAddLine(id, students?.FirstOrDefault(s => s.ActorId == id)?.Name ?? string.Empty, true))]));
    }

    public Task<LeaderAddResult> AddByPhoneAsync(Guid slotId, PlatformActorId caller, string? name, string? phone, CancellationToken cancellationToken)
    {
        AddedByPhone = (name, phone);
        return Task.FromResult(PhoneRefusal is { } code ? LeaderAddResult.Refused(code) : new LeaderAddResult(null, [new LeaderAddLine(null, name ?? string.Empty, true)]));
    }

    public Task<LeaderAddLine> AddRequesterAsync(Guid slotId, PlatformActorId caller, Guid requestId, PlatformActorId student, CancellationToken cancellationToken)
    {
        AddedRequesters.Add((requestId, student));
        return Task.FromResult(RequesterLine ?? new LeaderAddLine(student.Value, string.Empty, true));
    }
}
