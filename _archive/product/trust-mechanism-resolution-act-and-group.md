# Trust Mechanism — Resolution: Act = three contributions; group structure (closes K5)

Trace ID: TRC-TRUST-MECH-RES-005
Extends: trust-mechanism-edge-cases.md + spec, append-only.
Closes K5 (group class) and refines the act definition. Checked against trust-economy
invariants 2/3 and the earlier Host resolutions (TRC-TRUST-MECH-RES-001).

---

## RESOLVED — The act is the convergence of three contributions

An act is **the meeting of three contributions of different natures**; without any one,
there is no act:

| Contribution | Provided by | Nature |
|---|---|---|
| Access to physical space | **Host** | place |
| Knowledge / practice | **Teacher (Practitioner)** | skill |
| Payment / resource | **Student(s) (Client)** | resource |

"They gather in any case" — the physical gathering IS the act. The presence-key does
not *create* proof of a meeting that might not happen; it **records the fact of a
gathering that physically occurs.** Contributions converge → act occurred.

## Host = responsible person for the space (ownership-agnostic)

The **Host is the person responsible for the space** — regardless of ownership form:
- may be the **owner** of the premises, or
- may be someone **renting** the space for an activity.

What makes someone the Host in an act is **responsibility for providing the space on
stated conditions**, NOT title/ownership. (Consistent with the earliest resolution:
the Host is a human bearer of trust for the venue, risking their trust regardless of
ownership or staff count. Delegates act under the Host's trust.)

In the act, the Host represents the **space** (a condition of place), not themselves as
a teacher. The person is responsible; the contribution is the space.

## Trust moves along edges of matching nature (NOT three equal vertices)

The three contributions are necessary conditions of different nature — so trust moves
on **edges that match the contribution**, each by its own optional weighted signal:

- **Student ↔ Teacher** — trust about **knowledge** (was the practice / teaching real
  and valuable). The Host does NOT touch this edge (not theirs; touching it would be
  invariant 2/3 hearsay).
- **Student ↔ Host** — trust about **space & honoured conditions** (clean, safe, as
  promised). Each student may move this independently.
- **Teacher ↔ Host** — trust about **space & honest partnership** (conditions met,
  payment/terms honest).

So the Host *does* have trust edges (they are a contribution to the act, and a bearer
of venue trust) — but those edges are about **the reliability of the space and
conditions**, never about the quality of the teaching. This refines (does not overturn)
the earlier "Host does not judge the teacher↔student pair": correct — the Host has
their own edges (space), and does not move the teacher↔student edge (knowledge).

## Group class structure (closes K5)

A group class = **one teacher, N students, one Host slot.** Structurally it is **N acts
sharing two of the three contributions** (Host and Teacher are common; the student
contribution multiplies):

```
{student_1, Host, Teacher}
{student_2, Host, Teacher}
...
{student_N, Host, Teacher}
```

Trust-edge consequences:
- **Student_i ↔ Teacher** — one edge per student (N signals possible). Each student's
  trust about the knowledge is their own.
- **Student_i ↔ Host** — one edge per student (N signals possible). Each student's
  trust about the space.
- **Teacher ↔ Host** — **ONE edge per session**, not per student (they are a single
  pair regardless of how many students attend). One signal each direction.

**Students do NOT confirm or trust each other from co-attendance.** Student A and
Student B were both in the room, but they were not in an act *with each other* (neither
taught nor hosted the other). They co-present; no teacher↔student relationship exists
between them, so no trust edge forms. **This is critical anti-gaming:** "everyone in the
room confirms everyone" would recreate the transitive N×N inflation we killed with
TrustRank — a ring of 10 friends fabricating 90 mutual confirmations from one fake
class. Confirmation runs **only along real act edges** (student↔teacher, the
host-as-space anchoring the gathering), never all-to-all.

## Presence-key in a group
- The Host (responsible person) records the gathering — anchors that the bodies
  physically convened (the space contribution). Survives dead phone (Test 2): rests on
  the Host, not student devices.
- Each student↔teacher edge confirmed along that edge (mutual confirmation, K3 base).
- Host & teacher confirm the partnership once.
- Each presence is a fact; each trust movement is a separate optional human signal.

## Net
- **Act = convergence of space (Host) + knowledge (Teacher) + payment (Student).**
- **Host = responsible person for the space, ownership-agnostic.**
- **Trust on nature-matched edges:** knowledge (student↔teacher), space
  (student↔host, teacher↔host). No student↔student edge from co-attendance.
- **Group = N acts sharing Host+Teacher;** student edges per-student, teacher↔host
  once. No all-to-all confirmation (anti-gaming).

## Open items updated
- **K5 — CLOSED** (group = N shared-vertex acts; edges by nature; no student↔student).
- Act-role rule (one person, one role per act; distinct persons across roles) — still
  holds; here the three contributions are by distinct persons (Host responsible-person
  ≠ teacher ≠ student in a given triad). If one person would fill two contributions in
  the same triad, that triad's affected edge needs an independent counter-party (Test 3).
- Still open: Щаблі (GAP-5); Порука (GAP-4); kernel boundary (GAP-6); DEC-027
  Proposed→Decided; per-role projection of single Person ledger (authoring).
