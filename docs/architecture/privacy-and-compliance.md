# Privacy and Compliance

Trace ID: TRC-PRIVACY-001

## Data Categories

- personal profile data (client/staff identity and contacts)
- payment-related records (status/amount/reference, no raw card data)
- communication data (notification history)
- operational audit data

## Principles

- data minimization
- purpose limitation
- least privilege access
- secure processing and storage

## GDPR Readiness

- consent handling where required
- data export capability planning
- data deletion/anonymization workflows planning
- retention policies by category
- auditable access/change history

## Rules

- never store raw card data
- never log secrets or sensitive credentials
- avoid exposing personal data beyond required scope

## Ukrainian Market Considerations

- payment and communications patterns aligned to local providers/channels
- legal review for local data handling obligations

## Compliance Controls

- tenant-scoped data access
- security review for sensitive flows
- periodic policy review and update

## Deferred Controls — decided, not yet required

A control listed here is one whose absence is a **deliberate decision with a stated trigger**, not
an oversight. It is recorded so that the next person widening the surface it guards meets the
obligation before shipping, and so the decision can be revisited when the trigger fires — the
difference between "we chose not to yet, and here is when we must" and a silent gap.

### Contact-disclosure audit (#3128, owner ruling Danylo 2026-07-20)

**What it would audit.** #3111 shipped the first FlowOS surface that shows a client's **phone and
email** to another person — the «Хто записався» step (`SignUpListClient.GetAsync`,
`docs/ui/components/EventDetail/spec.md`). Nothing records that a disclosure happened: who opened a
class's contact list, when, for which class.

**Why not now.** Today's exposure is narrow and bounded — the **host of the tenant with an active
Host facet**, and the **class's own instructor for that class only**. Per-class, no export, no bulk
operation, no cross-slot surface; a viewer sees one class's roster at a time and must already hold
standing over that class. `auditable access/change history` sits under *GDPR Readiness* above, not
under shipped Compliance Controls, so this is the first real instance of that gap rather than a
deviation from an existing control.

**When it becomes required** — any one of these landing turns per-class standing into something
broader, or moves the data off-surface, and the audit ships *with* that change, not after:

- an **export** — a screen you read and a file that leaves the building are different privacy
  postures;
- the **Telegram mini-app**, or any client-side surface reaching the same contacts;
- a **cross-slot "who to call today"** view — this turns per-class standing into a studio-wide
  address book;
- **widening visibility** beyond host-of-tenant and instructor-of-this-class.

**What the control must be, when built** (so the trigger's implementer does not re-derive it):

1. **Durable and queryable, not a log line.** A Serilog entry nobody retains and nobody queries is a
   mechanism that looks like an audit and is not one. → a table (`actor`, `tenant`, `slot`,
   `disclosed_at`), queryable.
2. **Written by the read that returns the data** (`SignUpListClient.GetAsync`, and any future contact
   surface), so a second contact surface cannot be added without it — the write lives at the point of
   disclosure, never at key-render time.
3. **Survives client erasure.** The record keys on the **viewer** (actor) + slot + tenant, never on
   the client whose contacts were shown, so erasing the subject leaves the fact of the disclosure
   intact. It is an audit of *access*, not of client data.
4. **A refusal is not a disclosure.** `GetAsync` returns `null` for a viewer without standing and
   shows nothing; no row is written on that path. The write goes only where data is actually returned.
