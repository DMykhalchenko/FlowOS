---
paths:
  - "docs/process/pair-mode.md"
  - ".claude/agents/layer-scout.md"
---

# PR chaining — scout the next layer while writing this one

Trace ID: TRC-PROC-LEARNED-RULES-001

Owner request 2026-11-20, flowos-ops#2907. For a task delivered as a stack of layers (`AGENTS.md` → *A task is finished by its PR, or by layers decided up front*): while layer N is written, a read-only agent collects what layer N+1 needs, so N+1 starts without a pause for code reading. A living file: change it from what the trial below measured.

1. **Start the scout in the same turn you start writing layer N**, in the background (`Agent` with `subagent_type: "layer-scout"`, `run_in_background: true`), when a layer N+1 exists and is already decided. Give it, in the prompt: the issue and its layer plan, the contract layer N lays down (the types and signatures you are about to add), the layer to scout, and the `git` / `flowos` outputs it needs — it has no shell (`Read, Grep, Glob` only), so paste them.
2. **Do not wait for it.** Finish, test and open layer N as usual.
3. **Read its report when the notification arrives** — not before layer N's PR is open. There is no `TaskOutput` tool: the report comes back as the agent's final message.
4. **Keep the useful part where the next layer will look:** a comment on the layer's issue (the plan, the open questions) — not in `MEMORY.md`, which is a capped index of the current sprint. A report that names a decision nobody made is a question for the owner, not a plan.
5. **Verify before you trust.** A scout reads excerpts: a `path:line` it names is checked by opening it, and «not found» is a claim about what it searched, not a fact about the repository.

**Not for** a single-PR task, a layer whose design is still open, or one whose next step is a product question — the scout would document a guess.

**The trial (flowos-ops#2907, not yet run).** On the next stack of three or more layers, the issue records for each layer: was the report used, what it got wrong (a path, a line, a missed test), and the minutes between the previous merge and the first edit of the next layer. If two of three reports were wrong or unused, change or drop this rule, with the numbers.
