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
