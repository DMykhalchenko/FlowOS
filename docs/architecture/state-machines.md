# State Machines

Trace ID: TRC-STATE-MACHINES-001

## Principles

- transitions are explicit
- invalid transitions return typed errors
- state changes emit events
- state machine behavior is testable

## Booking

States:
- Requested
- Confirmed
- Waitlisted
- Cancelled
- Completed
- NoShow

Allowed examples:
- Requested -> Confirmed
- Requested -> Waitlisted
- Confirmed -> Cancelled
- Confirmed -> Completed
- Confirmed -> NoShow
- Waitlisted -> Confirmed

## Membership

States:
- Created
- Active
- Frozen
- Expired
- Cancelled

Allowed examples:
- Created -> Active
- Active -> Frozen
- Frozen -> Active
- Active -> Expired
- Active -> Cancelled

## Payment

States:
- Created
- Pending
- Succeeded
- Failed
- Refunded

Allowed examples:
- Created -> Pending
- Pending -> Succeeded
- Pending -> Failed
- Succeeded -> Refunded

## Order

States:
- Created
- Paid
- Cancelled
- Fulfilled

Allowed examples:
- Created -> Paid
- Created -> Cancelled
- Paid -> Fulfilled

## GiftCertificate

States:
- Issued
- Redeemed
- Expired

Allowed examples:
- Issued -> Redeemed
- Issued -> Expired

## Challenge

States:
- NotStarted
- InProgress
- Completed
- Expired

Allowed examples:
- NotStarted -> InProgress
- InProgress -> Completed
- InProgress -> Expired

## Tenant

States:
- Draft
- Active
- Suspended
- Archived

Allowed examples:
- Draft -> Active
- Active -> Suspended
- Suspended -> Active
- Suspended -> Archived

## PractitionerProfile

States:
- Draft
- Active
- Suspended
- Deleted

Allowed examples:
- Draft -> Active (`Activate`, needs at least one discipline)
- Draft -> Suspended, Active -> Suspended (`Suspend`, with a reason code)
- Suspended -> Draft (`Reinstate`, #12075): Suspend overwrote the prior state, so the profile returns to Draft and is published again with `Activate`
- any state -> Deleted (`Delete`)

An operator hides a practitioner from the catalogue through the reversible `SubjectHiding` layer, not through `Suspend` (DEC-139 §5). `Suspended` remains for profiles suspended before that layer existed, or through the old `/admin/practitioners/…/suspend` route.
