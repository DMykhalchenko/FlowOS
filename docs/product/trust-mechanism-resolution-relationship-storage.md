# Trust Mechanism — Resolution: Teacher↔Student relationship storage

Trace ID: TRC-TRUST-MECH-RES-009
Status: Resolves how the teacher↔student relationship is stored. Domain + privacy
decision. Append-only. Checked against market-thesis (no venue capture of human
capital), constitution Article II (no data-as-asset), and the notifications module
(INotificationChannel, in-product delivery).
Related: trust-mechanism-spec.md, market-thesis.md, human-first model, notifications.

---

## The relationship is STORED, not derived (and why that is the principle)

Earlier reasoning leaned toward "relationship = derived from act history" (like Довіра
balance is derived from the ledger). **That is wrong here, and the owner is right that
storage is the principle** — for a constitutional reason:

If the relationship existed only as a derivative of acts, it would NOT solve studio
capture — it would worsen it. Acts happen *in a studio*; if the relationship is just
"history of acts," then the studio where sessions occurred effectively holds the
evidence of the bond. **An explicitly stored teacher↔student relationship at the
PLATFORM level (not inside the studio tenant) is the structural defense:** the bond
belongs to the pair, lives outside any studio, and no studio can appropriate it because
no studio stores it. This is market-thesis made concrete.

Consequence: **the relationship can exist independently of acts** (a teacher may have a
relationship with a student before/without sessions) — precisely because it is stored
explicitly, not inferred from acts. The relationship is primary; acts are what happen
along it.

## Shape: a DIRECTED graph — two edges

The relationship is a **directed graph with two edges**:
- **teacher → student**
- **student → teacher**

Two directions, stored independently. This matters because the two directions are not
symmetric in control or meaning:
- Each side owns and controls **their own** outgoing edge.
- Either side can sever **their** direction independently (teacher stops considering
  someone a student; student unsubscribes/withdraws).
- The relationship is **platform-scoped** (`IPlatformOwned`, no TenantId) — like
  PractitionerProfile and the Довіра ledger. NOT tenant-owned. This is what prevents
  studio capture.

The bond belongs to the two people, not to a studio, and not unilaterally to one of
them. Portable: it follows both across studios.

## The three functions and how the model serves them

1. **Student sees which hosts have slots with their teacher.**
   Query: relationship(student → teacher) × slots(teacher, host). The edge gives "who
   my teachers are"; slots are already host-attached. The directed edge serves this.

2. **Teacher sees "my students."**
   The teacher → student edges enumerate them.

3. **Teacher notifies students — IN-PRODUCT ONLY; data is NOT handed over.**
   - Notifications are delivered **inside the product** (via INotificationChannel).
   - The teacher's edge grants the **right to send through the platform** — NOT
     possession of the student's contact details.
   - **No student data is transferred to the teacher beyond the necessary minimum**
     (e.g. a display name to address them — not phone/email as an exportable asset).
   - The student controls their inbound edge: severing it stops the teacher's ability
     to reach them.

This is the privacy-symmetric design: the relationship protects **both** sides — the
teacher from studio capture, AND the student from becoming a contact-list asset. The
teacher cannot extract a student database; they hold a *channel right*, revocable by
the student. Solving the teacher's problem does NOT create a student problem.

## Constitutional alignment
- **No data-as-asset (Article II):** teacher holds a channel right, not the student's
  contact data. The student is not a harvestable asset — neither for the studio nor for
  the teacher.
- **Market-thesis:** platform-scoped storage breaks studio's monopoly on the human
  bond; the relationship is portable and pair-owned.
- **Symmetry / minimal data:** only the necessary minimum flows to the teacher
  (addressing, not contactable raw data); delivery stays in-product.
- **Severability:** each direction independently revocable — consistent with trust as a
  living relationship, not a permanent record. (Note: severing the *relationship edge*
  does not rewrite the immutable Довіра *ledger* — past acts remain recorded facts;
  the edge governs current connection and channel-right, the ledger governs history.)

## Open / to author (Epic #452)
- **Edge state model:** active / severed-by-teacher / severed-by-student; what each
  state permits (slot visibility, notification right).
- **Necessary-minimum definition:** exactly what student data the teacher sees
  (display name only?) — a privacy decision to pin down, GDPR-aligned.
- **Relationship vs ledger separation:** the directed edge (current connection) is
  distinct from the Довіра ledger (immutable act history). Severing an edge must NOT
  delete ledger facts. Author this boundary explicitly.
- **Creation:** can a teacher create a student edge before any act (invite)? Implied
  yes (relationship is primary, not act-derived) — confirm and define the invite flow.

## Net
- Teacher↔student relationship = **explicitly stored, platform-scoped, directed graph
  (two independent edges).** Stored (not derived) is the principle that defeats studio
  capture.
- Functions served: slot-visibility (student→teacher), my-students (teacher→student),
  in-product notification (channel right, no data hand-over, student-revocable).
- Privacy-symmetric: protects teacher from capture AND student from being an asset.
- Edge ≠ ledger: severing connection never rewrites immutable act history.
