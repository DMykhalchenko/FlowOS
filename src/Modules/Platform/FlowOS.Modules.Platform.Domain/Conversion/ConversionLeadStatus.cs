// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Conversion;

// Persisted as a STRING (PlatformDbContext: .HasConversion<string>().HasMaxLength(32)), matching
// PrivacyRequestStatus — neither member order nor ordinal values reach the database, so adding one is
// additive and reordering is harmless.
//
// DEC-323 (#7588): the board's five states are Unanswered «нова», Answered «звʼязалися», BookingShown «показали запис»,
// SpaceCreated «простір створено» and Dismissed «не зараз». The first three are OPEN — the lead keeps its contact;
// SpaceCreated and Dismissed are CLOSED and anonymise it. Answered used to be terminal («відповіли»): a row left in
// it by the earlier queue now reads as «звʼязалися», an application that was answered and has not closed.
public enum ConversionLeadStatus
{
    Unanswered,
    Answered,
    Dismissed,
    BookingShown,
    SpaceCreated,
}
