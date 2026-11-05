// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Payments;

namespace FlowOS.Web.Leasing;

// #7354 (D18-H4, board RentLedger) — the head of «Оплати → Оренда»: «Чекає» (every charge still to collect, whenever it arose) and «<місяць>, отримано» (what was received in the month).
// It is the first row of the view and is drawn by RentLedgerSummary, not as a row: it carries no instant, so it takes no day header.
public sealed record RentLedgerSummaryItem(long DueKopecks, long SettledInMonthKopecks, int Year, int MonthNumber) : IEventFeedItem
{
    public static readonly Guid SummaryId = new("7354d18a-0000-4000-8000-000000000001");

    public string MonthWord
    {
        get
        {
            var name = CultureInfo.CurrentUICulture.DateTimeFormat.GetMonthName(MonthNumber);
            return name.Length == 0 ? name : char.ToUpper(name[0], CultureInfo.CurrentUICulture) + name[1..];
        }
    }

    Guid IFeedItem.Id => SummaryId;
    string IFeedItem.Title => MonthWord;
    string? IFeedItem.AccentElement => null;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Payment;
    bool IFeedItem.HasTime => false;
    DateTimeOffset IFeedItem.FeedTime => DateTimeOffset.MaxValue;
    DateTimeOffset IEventFeedItem.StartUtc => DateTimeOffset.MaxValue;
    DateTimeOffset IEventFeedItem.EndUtc => DateTimeOffset.MaxValue;
    bool IEventFeedItem.HasDiscipline => false;
    string? IEventFeedItem.InstructorName => null;
    string? IEventFeedItem.InstructorPhotoUrl => null;
    string IEventFeedItem.StudioName => string.Empty;
    string? IEventFeedItem.Location => null;
    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
    string IEventFeedItem.MetaIcon => "payment";
}

// A rent charge of the ledger. Asking = still Due: it stands under «Потребує дії» with the pill «Отримано» (D18-H5); every other row is history (D18-H6): a plain sum for money received,
// «безкоштовно» for a waived charge, «скасовано вчасно» with the sum struck through for a free cancellation, «пізнє скасування» in the terracotta with the sum kept for a late one.
public sealed record RentLedgerRowItem(RentChargeDto Charge) : IEventFeedItem
{
    public bool Asking => Charge.Status == "Due";

    // The detail sheet (settle / waive) is the one the old rent row opened.
    public RentChargeFeedItem AsChargeRow() => new(Charge);

    // The moment the row is about: a Due charge by when it was recorded, the others by when they were settled, waived or cancelled.
    public DateTimeOffset About => Charge.Status switch
    {
        "Settled" => Charge.SettledAt ?? Charge.RecordedAt,
        "Waived" => Charge.WaivedAt ?? Charge.RecordedAt,
        "Cancelled" => Charge.CancelledAt ?? Charge.RecordedAt,
        _ => Charge.RecordedAt,
    };

    Guid IFeedItem.Id => Charge.Id;
    string IFeedItem.Title => PayerName;
    string? IFeedItem.AccentElement => null;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Payment;
    DateTimeOffset IFeedItem.FeedTime => About;
    DateTimeOffset IEventFeedItem.StartUtc => About;
    DateTimeOffset IEventFeedItem.EndUtc => About;
    bool IEventFeedItem.HasDiscipline => false;
    string? IEventFeedItem.InstructorName => null;
    string? IEventFeedItem.InstructorPhotoUrl => null;
    string IEventFeedItem.StudioName => PayerName;
    string? IEventFeedItem.Location => null;
    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
    string IEventFeedItem.MetaIcon => "payment";

    private string PayerName => string.IsNullOrEmpty(Charge.PayerDisplayName) ? RentChargeStateFormatter.PayerFallback() : Charge.PayerDisplayName;

    ListRowFacts? IEventFeedItem.ListRow => Charge.Status switch
    {
        "Due" => new(PayerName, null, AdminMoneyDisplay.FormatCompact(Charge.AmountKopecks), FeedRowAction.Received, At: About, AtFormat: "ddd HH:mm"),
        "Waived" => new(PayerName, null, null, At: About, AtFormat: "ddd", Word: AdminText.Get("Rent.Row.Free")),
        "Cancelled" => new(PayerName, AdminText.Get("Rent.Row.CancelledInTime"), AdminMoneyDisplay.FormatCompact(Charge.AmountKopecks), At: About, AtFormat: "ddd", Struck: true),
        _ when Charge.IsLateCancelled => new(PayerName, AdminText.Get("Rent.Row.LateCancel"), AdminMoneyDisplay.FormatCompact(Charge.AmountKopecks), At: About, AtFormat: "ddd", DetailAlert: true),
        _ => new(PayerName, null, AdminMoneyDisplay.FormatCompact(Charge.AmountKopecks), At: About, AtFormat: "ddd"),
    };
}
