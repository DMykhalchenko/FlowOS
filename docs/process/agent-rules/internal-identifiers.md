# Internal identifiers — the full text behind AGENTS.md

Trace ID: TRC-PROC-AGENT-CONFIG-001

The finer conditions, reasons, measurements and cases behind the rules of `AGENTS.md`, moved here word for word on 2027-01-02 (#14146) so that a
session does not read them before every task. **`AGENTS.md` is the rule: where the two differ, it wins.** Change a rule there;
add a case or a measurement here.

## Internal identifiers — named here, valued elsewhere

This repository is headed for public open-core release (#1080), and every file below ships
verbatim the moment visibility flips. So an internal operational value — a host address, a
private chat id — is referred to by **the name of its environment variable** and is never
written down in a tracked file:

| Name | What it is | Where the value lives |
|------|------------|-----------------------|
| `FLOWOS_STAGING_HOST` | staging VPS address behind the `ssh flowos` alias | your `~/.ssh/config` (the alias already resolves it); recorded in flowos-ops `docs/runbooks/` |
| `Slack__TeamId`, `Slack__TopicChannels__<topic>` / `Slack__GeneralChannel`, `Slack__People__<n>__UserId` | the team Slack workspace, its six `#ops-*` channels, and the owner's member id (re-verified live on `compose_daemon_1`, #6447) | the daemon host's `compose/.env`, recorded in flowos-ops `secrets/ops.sops.env`; `flowos msg send` resolves them through the daemon |

The prod VPS address has been handled this way for longer — the runbooks write it
`<ProdVpsHost>` (see [Production](../../../AGENTS.md#production)). This section only extends that to the rest.

**Nothing needs the literal.** `ssh flowos` resolves its own host from your SSH config;
`flowos msg send` resolves the channel from the daemon. Do not guess an id, and never paste one back
into a tracked file to "make the example concrete" — that is exactly the drift this section exists to
stop, and it has already happened once (#1179 closed on the same cleanup; #4178 found the values
back). The Telegram chat ids this table carried until flowos-ops#2115 are retired with the team chat
(ADR-0002); they are still in git history, which is #4183's scope.

A `PreToolUse` edit guard blocks four shapes at author-time — a public IPv4 literal, a
`chat_id="<number>"`, a Slack team/channel/user id (`T`/`C`/`U` + 9-10 alphanumeric chars, and
only when the run carries a digit — an all-caps English word matches the bare shape too often
to gate on alone, measured at 215 matches with zero digits among them, #6466), and a Slack
bot/app token (`xoxb-`/`xapp-`/`xoxp-`) — in any tracked non-binary file, not only `.md`
(`CLAUDE.md` → *Guardrail Hooks*). It was `.md`-only until #4870, which is exactly how the values
came back into HEAD once already: a `.claude/hooks/*.test.py` fixture was invisible to the old
path filter. The Slack shapes were added in #6466, after the chat cut over from Telegram
(ADR-0002) left the guard's Telegram-only chat-id rule blind to their replacement. Redacting
these files does **not** redact **git history**, which still carries every value; that is
#4183's scope, deliberately not this section's (see DEC-090/DEC-103, `docs/domain/decision-log.md`).

**The tracker is public too.** Issues, PRs, reviews and comments in this repository are read by
anyone once it is public, and an edit keeps the old text in its revisions. Never write there:
personal data (a person's name with contact details, phone, e-mail, chat id), a host address, ssh
details, key paths, output of a production command (`printenv`, `sops`, logs with tenant data), SQL
or ids of real tenants and actors, or access-bypass rules. Say what was measured and where; a
value goes in flowos-ops, by the name above. A slip is fixed by editing the text **and deleting
its earlier revisions** (the cleanup of #12542, flowos-ops#3342), not by a follow-up comment.
