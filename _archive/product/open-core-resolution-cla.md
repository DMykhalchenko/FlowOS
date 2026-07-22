# Open Core — Resolution: Constitutional CLA (variant В)

Trace ID: TRC-OPEN-CORE-RES-002
Status: Resolves the CLA half of GAP-6 at the level of PRINCIPLE. The actual legal
instrument MUST be drafted by a lawyer (open-source + Ukrainian civic-organisation
law). This is direction, not legal text.
Extends: open-core-resolution-kernel-boundary.md (TRC-OPEN-CORE-RES-001).
Checked against constitution (II.5 kernel open; Article II never-sell/extract) and the
deferred governance transfer (constitution-governance.md).

---

## Decision — Constitutional CLA (rights collected, bound by the constitution)

A **Contributor License Agreement is adopted, in the constitutional variant (В):**
contributors grant rights, BUT the agreement binds those rights to the constitution.

Specifically the CLA must guarantee:
- A contribution to the **kernel stays open forever** (Apache 2.0, constitution II.5)
  — the contributor's open code can never be closed/made proprietary.
- Collected rights may be **used only within the constitution**, and **transferred only
  to the community civic organisation** (the deferred governance transfer) — **never
  sold to a corporation**, never used to betray Article II.
- Contributor retains attribution; the grant is to "the project that is bound to pass
  to the community," not to an owner who may capture it.

## Why this variant (the two rejected, with reasons)

| Option | Verdict |
|---|---|
| (A) Classic corporate CLA — broad grant incl. right to relicense into proprietary | **Rejected.** Signals "contribute to the open, I will close it" — toxic for a trust/return-power project; CLAs have a capture reputation and deter contributors. |
| (B) DCO (Developer Certificate of Origin) — no rights transfer, just "I may contribute this under the project license" | **Rejected as the solution** (good but insufficient): respectful and light, kernel stays Apache — but **does NOT collect rights**, so the governance transfer remains impossible as a whole. DCO suits a project that will never relicense or transfer; FlowOS intends to transfer. |
| **(В) Constitutional CLA — rights collected, bound by the constitution** | **Accepted** — solves the transfer (rights gathered) AND is not toxic (contributor knows their code won't be closed, goes to the community not a captor). Congruent with the constitution. |

## Why this is necessary NOW, not later (the irreversibility)
- Rights to transfer the project must be collected **from the first external
  contribution.** If external code arrives without the CLA, the contributor retains
  copyright; with hundreds of contributors, relicensing/transfer later becomes
  physically impossible (some unreachable, some refuse). The project would be frozen
  in its current state and **could never be passed to the community.**
- Therefore "CLA later" (licensing doc §13) **conflicts** with the intent to transfer
  power. Even though the governance transfer is *deferred*, the **right to make it must
  be secured from day one of external contribution.** This is the predicate that links
  Open Core to the deferred governance transfer.

## The deeper fit (CLA as an expression of the constitution)
This CLA itself becomes an expression of the constitution: "by contributing, you trust
— and that trust is structurally protected, because I cannot close or sell your
contribution." A CLA about trust, for a project about trust. The contributor grants
rights not to an owner-as-captor, but to a project that is **bound by its own
constitution** to stay open and to pass to the community.

## Honest boundaries
- **Not legal advice.** This is structure and intent. The instrument is non-standard
  (few off-the-shelf templates for a constitution-bound CLA) and **must be drafted by a
  lawyer** versed in both open-source licensing and Ukrainian civic-organisation
  (громадське об'єднання) law. Do NOT take a GitHub template.
- The CLA depends on the civic-organisation legal entity existing as the transfer
  recipient — that entity is currently deferred (post-MVP). **Sequencing tension:** the
  CLA's transfer clause names a recipient that does not yet legally exist. Options:
  (a) draft CLA now naming "a community civic organisation to be established,"
  (b) start with DCO as a bridge and adopt the constitutional CLA once the entity
  exists. **This is the one open sub-question** (see below).

## Open sub-question (to resolve before first external contribution)
The civic-organisation recipient is deferred, but the CLA must name a transfer target.
**Decide:** (a) constitutional CLA now, naming "a civic organisation to be
established" (lawyer confirms enforceability of a future-entity clause under Ukrainian
law), or (b) DCO bridge now → constitutional CLA when the entity is registered. Note:
(b) reopens the irreversibility risk (contributions under DCO during the bridge are not
rights-collected) — so (a) is safer IF the future-entity clause is legally sound. This
is a lawyer question.

## Net
- CLA = **constitutional variant (В)**: rights collected, bound to stay open + transfer
  only to the community + never sold. Adopted in principle.
- Must be lawyer-drafted (open-source + UA civic-org law).
- One open sub-question: future-entity clause now (a) vs DCO bridge (b) — lawyer call.
- This + the kernel/Pro boundary (RES-001) together resolve GAP-6 at the principle
  level. Remaining Open Core work is cleanup (§3–5 vs §16, Щаблі ref, duplicate doc).
