# Release Changelog

Trace ID: TRC-PROC-RELEASE-WINDOW-001

## Purpose

Users should learn what changed without reading an engineering feed. Each weekly release window
(`release-windows.md`) publishes one changelog: short, user-facing sentences, grouped by who they matter to.
This document fixes **what an entry is, where it comes from, and where it lives**. The page that shows it
is `docs/ui/pages/whats-new/spec.md`; the notification that points at it is #6976.

## What becomes an entry

An entry comes from a **closed issue** that was shipped in the window and carries **both**:

1. an **audience label**, and
2. a **release note** — one user-facing sentence.

An issue with no audience label is **internal and is excluded**. There is no separate "internal" label:
the absence of an audience is the signal, so a forgotten label drops an entry instead of leaking
engineer-speak to users.

### Audience labels

| Label | Who reads it |
|---|---|
| `audience:practitioner` | teachers and practitioners |
| `audience:studio` | studio owners and administrators |
| `audience:client` | students and clients |

An issue may carry several; it then appears under each. The name is `audience:`, not `role:` — `role` already
means an authorization role and the *Owner Role* field in this repo, and the changelog is about who *reads* a
note, not who may do something.

### The release note

A single line in the **issue body**:

```
Release note: <one sentence a user would understand, in Ukrainian>
Release note (en): <optional English sentence>
```

The English line is optional; when it is absent the page shows the Ukrainian one. The issue **title** is not
used: titles are written for engineers (`fix(ui#6987): …`) and a changelog built from them reads like a
commit log. A closed issue with an audience label but **no release note is a finding, not an entry**: the
generator reports it and the reviewer of the changelog PR fills it in or removes the label.

Adding `Release note:` as an optional field to the issue templates is a follow-up, not a precondition: the
generator reads the line wherever it appears in the body.

## Where it lives

One file per window: `docs/changelog/<YYYY>-W<WW>.md`, where the window id is the **ISO week of the
Thursday** the window promotes on.

```markdown
# 2026-W41

## practitioner
- Тепер запис на заняття не губиться, якщо сторінка була відкрита довго. (#6932)

## studio
- Журнал дій оператора показує привʼязку відгуку до задачі. (#6988)

## client
- Нова кнопка «Зворотній зв'язок» на кожній публічній сторінці. (#6986)
```

- Sections are exactly `practitioner`, `studio`, `client`, in that order; an empty one is omitted.
- Each bullet is `- <sentence> (#N)`. The `#N` is the **FlowOS issue number**, never a PR number — the
  feedback flow matches a message's linked issue (`FeedbackSubmission.LinkedIssueNumber`, #6988) against it.
- The web project **embeds `docs/changelog/**` as resources**. `/whats-new` therefore needs no GitHub call
  at runtime and shows exactly what shipped in the running image, not what is on `main` now.

## Who writes it and when it counts as published

1. **Generate.** `flowos changelog --window <id>` (flowos-ops#2248) lists the issues closed in the window,
   groups them per audience label, and writes the file. It also reports closed issues that have an audience
   label but no release note.
2. **Review.** The file goes through an ordinary PR. A human reads every sentence: the tool selects, a
   person decides what a user should read.
3. **Published** means **the file is in `main` and in the deployed image**. Staging shows it on merge;
   production shows it when the window's image is promoted. Nothing publishes it separately.
4. **Announce.** When the window closes, the release marker raises `ReleaseNotePublished` (#6976), whose
   payload carries the **released issue numbers** of the window so a consumer does not re-parse the file.

## What this does not decide

- Whether a user may hide or filter by audience beyond the page's own filter — see the page spec.
- Releases made outside a window (a hotfix): they are entries of the window in which they are promoted.
- The in-app notification text and its audience scoping — #6976.
