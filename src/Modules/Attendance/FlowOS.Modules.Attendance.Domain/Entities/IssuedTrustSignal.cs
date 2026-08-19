// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Domain.Entities;

// The aggregate's durable memory of a signal already issued on one edge — the dedup key
// (one per signaller→subject→edge) and the read source for the reflection inbox. The transient
// tenant→platform seam fact stays TrustSignalIssued; this never leaves the Attendance context.
public sealed class IssuedTrustSignal
{
    public TrustSubjectRef Signaller { get; private set; }
    public TrustSubjectRef Subject { get; private set; }
    public ActRole EdgeKind { get; private set; }
    public TrustSentiment Sentiment { get; private set; }
    public DateTimeOffset IssuedAtUtc { get; private set; }

    private IssuedTrustSignal() { }

    public IssuedTrustSignal(TrustSubjectRef signaller, TrustSubjectRef subject, ActRole edgeKind, TrustSentiment sentiment, DateTimeOffset issuedAtUtc)
    {
        Signaller = signaller;
        Subject = subject;
        EdgeKind = edgeKind;
        Sentiment = sentiment;
        IssuedAtUtc = issuedAtUtc;
    }
}
