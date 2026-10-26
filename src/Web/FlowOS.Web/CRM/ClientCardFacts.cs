// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.CRM;

// The three rows of the student card the board draws beside «Абонемент» and «Відвідування» (StudentCard, D25-S3; #8286 layer 7b).
// A row the person has nothing for is NULL here and absent on the card — never a placeholder, never a zero.
public sealed record ClientNextClass(DateTimeOffset StartUtc, string Title, string? HallName);

// The last money RECEIVED from the person in this studio (a completed or accepted charge/cash row; a refund and a pending one are not «оплата»).
public sealed record ClientLastPayment(long Kopecks, DateTimeOffset AtUtc);

// The plan the person is enrolled in. Step is the one they are on (completed + 1, never past Total); a finished plan says so instead.
public sealed record ClientLearning(string PlanTitle, int Step, int Total, bool IsCompleted);

public sealed record ClientCardFacts(ClientNextClass? Next, ClientLastPayment? LastPayment, ClientLearning? Learning)
{
    public static readonly ClientCardFacts None = new(null, null, null);
}
