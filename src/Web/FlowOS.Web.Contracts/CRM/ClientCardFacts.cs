// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.CRM;

// The three rows of the student card the board draws beside «Абонемент» and «Відвідування» (StudentCard, D25-S3; #8286 layer 7b).
// A row the person has nothing for is NULL here and absent on the card — never a placeholder, never a zero.
public sealed record ClientNextClass(Guid SlotId, DateTimeOffset StartUtc, string Title, string? HallName);

// The last money RECEIVED from the person in this studio (a completed or accepted charge/cash row; a refund and a pending one are not «оплата»).
// PayerActorId is the account of the person when they have one: an order is keyed by the client OR by the account, so «Оплати» of the person needs both (#13873).
public sealed record ClientLastPayment(long Kopecks, DateTimeOffset AtUtc, Guid? PayerActorId = null);

// The plan the person is enrolled in. Step is the one they are on (completed + 1, never past Total); a finished plan says so instead.
public sealed record ClientLearning(Guid PlanId, string PlanTitle, int Step, int Total, bool IsCompleted);

// The head's contact status (D25-S1, DEC-153): whether the VIEWER can reach this person by phone. NULL for a person with no account — the board draws no
// status there («без облікового запису · додано вручну»). It answers a permission, never a number: the value is read by the call key, behind its audit (#6562).
public sealed record ClientCardFacts(ClientNextClass? Next, ClientLastPayment? LastPayment, ClientLearning? Learning, bool? PhoneDisclosed = null)
{
    public static readonly ClientCardFacts None = new(null, null, null);
}
