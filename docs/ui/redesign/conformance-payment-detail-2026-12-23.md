# Payment detail sheets against their boards (#10655, second route group)

Trace ID: TRC-UI-CONFORMANCE-PAYMENT-001

Static pass over `PaymentDetail` (space) and `MyPaymentsBody` (student), then a live pass on staging on 2026-12-23
with the stand state `student-payments` (`pays.host@` and `pays.student@demo.flowos.ua`), at 390x844, light theme; the
two lists were also shot at 1440x900. The staging release flag that touches these sheets is
`Release.Payments.ProviderReceipt` (on).

## Seen live

| Screen | State | Verdict |
|---|---|---|
| `/admin/payments` | list | Debt row wrote «300,00 ₴», the other rows «300 ₴»; board `Payments` writes whole hryvnias (#7354). Fixed with this document for the debt row, the overpaid row and their sheets |
| host sheet | paid online (LiqPay) | rows as `PaymentDetailSettled`, not compared by pixel |
| host sheet | not finished (expired attempt) | no board |
| host sheet | refunded | no board |
| host sheet | unpaid order | `DebtDetail`, not compared with its board in this pass |
| `/me/payments` sheet | paid in cash | no «За що»; the board's example is a membership purchase, which this state is not |
| `/me/payments` sheet | refunded in cash | way row as `MyPaymentDetailRefund`; no «Причина» row (the seeded refund's reason code was not read) |

## Read in code only, not seen live

| Finding | Where | What it needs |
|---|---|---|
| A paid membership purchase has no «За що» row | `MyPaymentsBody.SheetRows` | bug #13380 |
| `RefundReason` names five reasons; paid twice, late after failure, merge duplicate, amount mismatch, reversed, order voided and purchase cancelled get no «Причина» row | `MyPaymentsBody.RefundReason` | owner: no board gives these texts |
| Boards of a refund draw no «Створено» row, the sheet draws it | `PaymentDetail.razor` | a board or code edit once a refund-owed row can be shot |
| Failed, expired, refunded and «no client» states of the host sheet have no board | `PaymentDetail.razor` | owner: draw or leave as built |

## Not reachable on this stand state

Online waiting for the bank, provider receipt, late payment after a failure, refund unconfirmed, paid twice, refund owed:
no seed produces them for these two accounts, and they need a real monobank or LiqPay test payment.
