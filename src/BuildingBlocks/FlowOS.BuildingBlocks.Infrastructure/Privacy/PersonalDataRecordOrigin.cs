// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Infrastructure.Privacy;

// Persisted as a STRING (see the mapping), so neither member order nor numbering reaches the database.
public enum PersonalDataRecordOrigin
{
    // Described by the event as it was committed — the ordinary path.
    Event,

    // Written by the one-time backfill for data predating the outbox (#4629; the outbox landed in
    // migration 20260712124900, 12 July 2026). Kept distinct because the two have different fidelity:
    // an Event row is what the system recorded at the moment it happened, a Backfill row is what the
    // aggregate looked like on the day the job ran. A later bug will need to tell them apart, and by
    // then nobody will remember which rows were which.
    Backfill,
}
