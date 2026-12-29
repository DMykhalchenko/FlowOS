// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Domain.Entities;

// That a participant answered the question after the class, and when (#13699). The content is not here: «Ні» still
// creates no signal (D20-T5), and what «Так» marked is an IssuedTrustSignal.
public sealed class FinishedReflection
{
    public TrustSubjectRef Subject { get; private set; }
    public DateTimeOffset FinishedAtUtc { get; private set; }

    private FinishedReflection() { }

    public FinishedReflection(TrustSubjectRef subject, DateTimeOffset finishedAtUtc)
    {
        Subject = subject;
        FinishedAtUtc = finishedAtUtc;
    }
}
