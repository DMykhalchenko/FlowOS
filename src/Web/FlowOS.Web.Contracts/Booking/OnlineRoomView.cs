// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Booking;

// #7376 (D17-O6) — what the host sees of an online class that is running: «у кімнаті · записані · ще ні». Counts only — nobody is named
// here (the host's list is the conduct roster), and no link travels with it. InRoom counts the CONFIRMED participants who joined through
// FlowOS (Booking.OnlineJoinedAtUtc); someone who opened the link elsewhere is not counted, which is why the label says «у кімнаті» and
// the rest «ще ні» rather than claiming anyone is absent.
public sealed record OnlineRoomView(int InRoom, int Booked)
{
    public int NotYet => Math.Max(0, Booked - InRoom);
}
