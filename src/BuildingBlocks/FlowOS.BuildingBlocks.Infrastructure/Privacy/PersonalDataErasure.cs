// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.BuildingBlocks.Infrastructure.Privacy;

// A standing instruction to remove one subject's projected records (#4618).
//
// The instruction is written in the same transaction as the erasure that raised it, so it exists if
// and only if the data was actually scrubbed. The removal itself happens on a later sweep, because
// deleting the rows means querying for them and a query inside SaveChanges runs on a context that is
// mid-save — the same constraint that put actor resolution in a background pass.
//
// That split is what makes the guarantee statable: erasure may be a moment late, but it cannot be
// LOST, which is the property a compliance obligation actually needs. A best-effort delete attempted
// inline would have neither.
public sealed class PersonalDataErasure
{
    public long Id { get; private set; }

    public PersonalDataSubjectKind SubjectKind { get; private set; }
    public Guid SubjectId { get; private set; }
    public TenantId? SubjectTenantId { get; private set; }

    public DateTimeOffset RequestedAtUtc { get; private set; }

    // Null until the sweep has removed the records. Kept rather than deleted: the fact that an erasure
    // was carried out is itself the audit trail that it was, and a row that vanishes proves nothing.
    public DateTimeOffset? CompletedAtUtc { get; private set; }

    // How many projected records the sweep removed. Zero is a legitimate answer — a client who left no
    // describable trace — and is worth telling apart from "not swept yet", which CompletedAtUtc does.
    public int RemovedRecords { get; private set; }

    private PersonalDataErasure() { }

    public static PersonalDataErasure Requested(PersonalDataSubject subject, DateTimeOffset now) =>
        new()
        {
            SubjectKind = subject.Kind,
            SubjectId = subject.Id,
            SubjectTenantId = subject.TenantId,
            RequestedAtUtc = now,
        };

    public void Complete(int removedRecords, DateTimeOffset now)
    {
        RemovedRecords = removedRecords;
        CompletedAtUtc = now;
    }
}
