// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Privacy;

// The reconciliation report the DoD asks for (#4629) -- a number, not an assumption. ActorsTouched is
// the distinct (tenant, client) pairs PersonalDataProjectionBackfillJob considered across every
// module, whether or not any of them already had every instance covered.
internal sealed record PersonalDataBackfillResult(
    int ActorsTouched,
    int ClientRowsWritten,
    int BookingRowsWritten,
    int TrialRowsWritten,
    int WaitlistRowsWritten,
    int AttendanceRowsWritten);
