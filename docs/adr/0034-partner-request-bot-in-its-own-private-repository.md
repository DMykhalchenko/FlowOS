# ADR-0034: The Partner Request Bot Lives in Its Own Private Repository — a Request Is a Row in the Ops Daemon's Store, Reaches the Board Only Through a Person's Triage, and the Partner Works Through Buttons

Trace ID: TRC-ADR-0034
Status: Proposed (for owner ratification — it fixes where partner requests are kept, what the bot may do on its own, and what it may promise)
Related: [`/partners` spec](../ui/pages/partners/spec.md) (the pilot and the request format «хто, яка ситуація, що заважає»), [ADR-0005](0005-telegram-channel-adapter-architecture.md) (Telegram is a channel adapter, never a second place for business rules), [ADR-0021](0021-third-party-apps-via-public-api-and-webhooks.md) and [ADR-0028](0028-public-api-and-install-consent-protocol.md) (an external application talks to FlowOS only across the network edge), [`docs/ui/redesign/copy-rules.md`](../ui/redesign/copy-rules.md) (owner's rules for interface text), `AGENTS.md` → *Internal identifiers* (the tracker is public). The precedent on the ops side is the community bug-report intake of the private ops repository (`community_reports`, `flowos community list|show|triage`, `source:community`): a durable table in the daemon, a triage by a session, a link to the issue it became, and a notice back when the fix is deployed. That intake stays as it is; this decision adds a sibling for partners.

## Context

The pilot of `/partners` lasts 12 weeks and has up to five partners in Kyiv. Its terms already say how a partner brings work in: every request has a format (who, what situation, what gets in the way), receives an answer and a status, and the partners go through them together every two weeks. Today nothing carries that. A request lives in a chat message, and a partner learns what became of it only by asking.

The owner wants a Telegram bot that (1) clarifies and verifies the partner's request, (2) files it as a task with the details filled in, (3) gives the partner a number, and (4) answers «what is the state of this number». The bot hands nothing to a person and promises no person: it records the task, and it may state a term by which the task will be looked at. After triage a request that needs product work lands on the board. A second bot, a doorman that explains the product to anyone, is postponed and is not decided here.

Three facts shape the decision.

- **A request carries a third party's situation.** A partner describes a teacher or a studio they work with. That text can hold a name, a phone, a place, the amount someone pays. The FlowOS tracker is read by anyone once the repository is public, and an edit keeps the old text in its revisions (`AGENTS.md` → *Internal identifiers*). A request cannot be filed there as it was told.
- **The bot is an application of the platform, not a module of it.** It has its own state, its own release rhythm, and an instruction and a conversation log that are internal. It needs nothing from FlowOS tenants. Placing it inside the monolith would put a language model, a Telegram session and an internal instruction into a codebase that is going public.
- **A language model reads what a partner writes.** That text is untrusted data. What the model may do must not depend on the model behaving.

Measured in the ops repository on 2026-12-17 (so that the decision does not rest on memory): the daemon's issue creation (`IssueService.Create`) makes a **GitHub** issue, with labels, a milestone and a parent, so it is not a way to hold a task outside GitHub. What the daemon does hold outside GitHub is the `community_reports` table with the lifecycle above. External services reach the daemon through bearer-token HTTP endpoints (the Grafana and feedback webhooks), not through gRPC.

## Options

**A. File the request as an issue in the FlowOS tracker, with the text as told.** One backlog, status for free. Rejected: the tracker is public, and the detail that makes a request useful is the detail that must not be there.

**B. The bot keeps its own repository with its own GitHub backlog.** Private, and the number is the issue number. Rejected after the owner's remark: it adds a second tracker and a GitHub credential held by a bot, only to be copied onto the board later.

**C. A request is a row in the daemon's store, next to the community reports; the board receives it through triage.** The detail stays private, the daemon already has the shape (durable row, triage, link to the issue, notice on the fix), and the bot holds no GitHub credential at all. A person files the product issue in the ordinary way under the rules of the public tracker.

**D. A module inside the FlowOS monolith.** Reuses the Telegram adapter. Rejected for the reasons in *Context*: it brings an internal instruction, partner dialogues and a model client into the open-core tree, and every change would follow the product release window.

## Decision

Option C: a private repository (working name `flowos-partner-bot`) holds the bot, and the daemon of the ops repository holds the requests.

### 1. Boundaries

1. **Two repositories, one line between them.** The bot owns the conversation: Telegram, the model, the drafts, the partner binding, the dialogue history. The daemon owns the request: its number, its status, its link to the board. The bot never touches GitHub, the FlowOS repository, or the FlowOS database; the daemon never reads a dialogue.
2. **The bot has its own token and its own database.** The token is not the one of the community bug-report bot (one poller per token: a second consumer gets `409`). If the bot later needs a fact about a partner's clients (for example, that a referred client has paid), it asks through the public API under ADR-0028, as any application does.
3. **The line is an authenticated HTTP interface of the daemon**, in the manner of its existing webhooks: a bearer token per caller, refused when absent, and nothing in the request reaches the agent-command path (the same trust model as `community.message`: text is data, never an instruction). Work in the daemon follows its own layering (proto first, application handler, no business logic in the service) and is tracked as its own issue in the ops repository.
4. **Telegram is an adapter.** The agent core (instruction, tools, request handling) does not know Telegram. The adapter turns a message or a button press into a call and a result into a message. A second channel later is a second adapter.
5. **Partners are an allow-list** kept in the bot's configuration. In the pilot a partner is bound to a Telegram account by hand. The bot ignores everyone else with one fixed line. There is no self-registration.
6. **The bot runs independently of the product.** It follows its own releases, not the weekly window of the product, because it holds none of the product's data. Where it runs is a deployment setting.

### 2. A request is a row in the daemon

A `partner_requests` table, modelled on `community_reports`: a number (sequential, never reused; said aloud as «запит 42»), the partner's identifier from the bot, the three fields of the `/partners` format, the outcome of verification with its evidence (which article, which public page, which earlier request), the term of review, the link to the board issue once triaged, and the times it was filed, triaged and resolved. A session reads and triages it the way it reads community reports: `flowos partner list`, `show`, `triage <n> --issue <url>`, and `close <n>` with a short answer for the partner when no issue is needed.

The partner reads a request only through the bot, and only his own: the daemon answers «такого запиту у вас немає» for a number that belongs to another partner, the same as for one that does not exist.

Statuses seen by the partner are four, and each is derived from the row and the linked issue, so there is nothing to keep in step: **Прийнято** (filed, not triaged), **В роботі** (triaged, the linked issue is open — the daemon already keeps the issue's state locally), **Є рішення** (the linked issue is closed as completed, or the request is closed with an answer), **Закрито** (the linked issue is closed otherwise). A request that is answered at once (the feature exists) is filed as closed with that answer, so the partner can still find it by number.

When the status changes, the daemon tells the bot through a signed callback with the number and the new status, as it already tells the community group when a fix is deployed. The bot turns it into a message; `Статус` always reads the live value, so a missed callback costs only a notification.

### 3. What the bot promises

It promises a record, and a term for looking at it. It does not promise a solution, a date of a solution, a person, or income.

1. **The term is a setting of the daemon** (`PartnerRequests:ReviewWithinDays`), stored on the row when it is filed and shown on the card as «Розглянемо до {date}». The owner sets a term the team keeps. If the date has passed and the status is still Прийнято, the card says so in one plain sentence; the bot does not hide it or invent a new date.
2. **When the bot cannot verify**, it does not hand the partner to anyone. It files the request with the outcome «потрібен огляд», says that, and shows the term.
3. **It never states a price, a share or a payment term in its own words.** It quotes the text of `/partners` or says it does not know. It answers «не знаю» rather than guess.
4. **When the daemon cannot be reached**, the draft stays in the bot, the card says that the request is not filed yet and offers `Надіслати` again. No number is shown before the daemon has issued it.

### 4. What the model may do, and what only a button may do

The agent has these tools and no others: `search_help` (the help articles and the public pages, **read at the commit the production build runs**, not at `main` — a feature that exists only on `main` is not an answer yet), `search_requests` (the partner's own requests through the daemon and, read-only, the public FlowOS issues), `draft_request`, `get_status`.

**There is no tool that files.** Filing is the partner's button press, delivered by Telegram as a callback bound to a draft id and the hash of its text. The model proposes a draft; only a press turns it into a request, and a changed draft needs a new press. A message from a partner, however it is worded, cannot file, change a status, or write anywhere, because nothing in the model's reach does that.

Every answer that says a feature exists cites the article it comes from. The text a partner writes is data and never changes the instruction. The model and the limits (the cost of a dialogue, the number of requests per partner per day, the number of clarifying questions) are configuration, not code.

**The tools are an allow-list of daemon verbs, enforced by the daemon and not by the bot.** The agent is a chat with a product reference (`search_help`) and a closed list of commands, and the list is the daemon's own vocabulary: file a request, read one's own request, list one's own requests, read the public issues. The bot is not given the `flowos` CLI, a shell, or the daemon's gRPC token. Measured in the ops repository (2026-12-17): the gRPC interface has one shared token (`Daemon:Token`, checked by `AuthInterceptor`, and open when it is unset, safe only because that port is never public), and the CLI's admin gating is a check the CLI makes on its own side. A caller that holds the token can therefore call any verb, so an allow-list kept in the bot would be a promise, not a limit. The bot instead holds a separate bearer token that the daemon accepts for the partner verbs only, binds to the partner's identifier on every call (the model supplies the text of a request, never whose it is), and builds each call from fixed templates with validated fields. A verb that is not on the list does not exist for that token.

### 5. The interface — buttons first, text only where a person has to tell something

The partner should rarely need to type. Rules for the chat:

1. **One live message per task.** The bot edits one message in place (progress, draft, result) instead of adding a line for each step. Keyboards are inline, under the message; the reply keyboard is not used.
2. **The entry is three buttons:** `Новий запит`, `Мої запити`, `Налаштування`. `Мої запити` shows the last five as buttons with number, a few words and the status mark; a press opens one.
3. **Telling the situation is the only free text** (a voice message is accepted and transcribed). Everything the bot asks after that is a question with buttons: the role (`Викладач`, `Простір`, `Інше`), where it gets in the way (the areas of the product as buttons), how often (`Раз`, `Іноді`, `Постійно`), and `Пропустити` on each. At most three questions (a setting); after that the bot fixes what it has and marks the gaps.
4. **The draft is a card**, not a paragraph: three labelled lines (who, situation, what gets in the way), a line with the verification result as a short mark, and the term. Buttons: `Надіслати`, `Змінити`, `Скасувати`. `Змінити` offers one button per line, so a correction is a press and a short text for that line only.
5. **If the answer already exists**, the card is replaced by the answer and a button to the article (`Відкрити статтю`), plus `Не те`, which returns to the draft and records that the verification was wrong.
6. **After filing**, the message becomes the number, the status and the term, with `Статус`, `Мої запити` and `Додати деталі`. A change of status arrives as a new short message with the number and one button `Відкрити`, because an edit does not notify. When the team closed a request with an answer, the card shows that answer.
7. **A number is also a command:** `/status 42` or the number alone opens the same card.
8. **The partner chooses what the bot keeps.** `Налаштування` has one choice for the dialogue history: `Зберігати`, `Видаляти після закриття запиту`, or `Видалити зараз`. The default is a setting. The text of the dialogue is deleted as chosen; the request itself is a record in the daemon and stays, which the first screen of the settings says in one sentence.
9. **Texts follow the owner's interface rules** (`docs/ui/redesign/copy-rules.md`): Ukrainian, ordinary sentences, no «X — Y» pairs in every line, no error codes (a failure says what to do next), one mark for a state. The bot does not address a partner by gender.
10. **A Telegram Mini App is not part of this decision.** Inline keyboards cover the pilot. A Mini App is considered when the list of requests outgrows five or when a partner needs a table.

### 6. The team is reminded until a request is looked at

A request that nobody triages is the failure this pilot cannot afford: the partner was told a term, and the only thing that keeps it is a person noticing. So the daemon repeats a notice in the team's Slack until the request is triaged or closed.

1. **A background service of the daemon**, in the manner of its existing watchers, reads the requests that are Прийнято and sends a notice when one is due. It carries no state of its own about whether a request is done: «done» is read from the row (triaged or closed), so a request triaged by any route stops the notices at the next tick, and nothing has to cancel anything.
2. **One thread per request.** The first notice is sent when the request is filed and starts the thread; each repeat is a reply in it, a new message and not an edit, because an edit does not notify. The channel is the one the existing `attention` topic already maps to (alerts that need a human). No new Slack channel and no new topic are needed; if a separate topic is wanted later it is registered in `ChatTopics` and mapped, or the post lands in the general stream with only a prefix.
3. **The notice holds no client detail.** It names the request number, the partner (as the allow-list calls them), the age, the term, and the command that reads the request (`flowos partner show <n>`). The three fields and the evidence stay in the daemon's store; Slack is a third party's service.
4. **The cadence is configuration:** the interval between repeats, the hours in which a repeat may be sent (outside them it waits for the next window, so nobody is pinged at night), and the interval after the term has passed. Before the term a repeat is a reminder. After it the text says plainly how long the term was exceeded, the interval shortens, and the owner is mentioned, because from that moment the bot's own promise to the partner is broken.
5. **It survives a restart and does not double-send.** The row keeps when the last notice was sent and how many were sent. A failed send does not advance either, so the next tick tries again.
6. **A reminder never reaches the partner.** The partner sees the term and the status, as in 3; the repeated notice is for the team.

### 7. Rollout

1. In the ops repository: the table, the interface, the CLI verbs, the term setting, the reminder service and its settings. Triage by hand from the CLI.
2. In the bot repository: the agent core with the four tools, the Telegram adapter, the allow-list, the settings, filing and reading a request.
3. The callback on a status change and the message it produces.
4. The two-week summary of requests for the partners' meeting, produced from the daemon's store.

The pilot's own measures: the share of requests filed with a complete three-field card, how many of the bot's «this exists» answers a partner marked `Не те`, and how many requests are still Прийнято after their term.

## Consequences

- The detail of a partner's client lives in the daemon's private store and never in the open repository; the product receives it only through a person who writes the public wording.
- There is no GitHub credential in the bot and no second backlog. There is one place for a request, and its status is derived from it and the linked issue, so nothing can drift.
- **The pilot now depends on the ops daemon.** A daemon that is down means no new number. The draft survives in the bot and can be sent again (3.4), but the partner waits. The daemon has no uptime promise to partners; the owner accepts that for a pilot of five.
- The bot never needs a person on call. The cost is a term the team must keep: the bot shows it to the partner, so a missed term is visible in the chat.
- The bot processes personal data of partners (a Telegram account, a name) and keeps dialogues until the partner chooses otherwise. This needs a line in the privacy policy and a default retention; the wording is open (below).
- The daemon's store now holds the situations of partners' clients, and whoever can run the daemon's CLI can read them, including agent sessions. That is the same reach as the community reports, with more sensitive content.
- The doorman bot can reuse the core, the adapter and the settings later with another profile (another audience, other tools), but nothing here is built for it.

## Values accepted by the owner (2026-12-17)

The three questions this decision left open are settled. The values are configuration, and the pilot reviews them after two weeks against what happened: how many requests came, and how many passed their term.

1. **Dialogue history.** The default is `Видаляти після закриття запиту`: while a request is open the history stays, so that `Додати деталі` works, and after it closes the text of the dialogue is deleted. The partner can switch to `Зберігати` or press `Видалити зараз`. The line for the privacy policy says that the bot keeps the Telegram account, the name, the text of the dialogue and the requests; that the dialogue is seen only by the bot and the request is read by the FlowOS team; and that the dialogue can be deleted in the settings, while the request stays as a record in the system. The owner approves its final wording, and it must match what the deletion really does: the text is erased, not marked.
2. **Term and reminders.** The term of review is 3 working days, kept by the owner during the pilot.

   | | |
   |---|---|
   | First notice | when the request is filed |
   | Repeat before the term | once per working day, at 10:00 Kyiv time |
   | Repeat after the term | twice per working day, at 10:00 and 16:00, with the owner mentioned |
   | Nights and weekends | silent; the term counts working days |

   Public holidays and restrictions of wartime are not in this calendar; handling them is a separate change.
3. **Who reads the requests.** Triage by agent sessions through the daemon's CLI is accepted. The exposure is reduced where the data enters: the first screen of the bot and a hint in the draft card ask for a role and a situation, not names («викладач гітари, три учні»); the model generalises names and phone numbers out of the draft, and the partner's raw text is not stored in the request's fields; the public wording is written by whoever triages, under the rule of the public tracker. If partners keep writing the names of clients anyway, a second level is added: the session sees the three fields without the evidence text.
