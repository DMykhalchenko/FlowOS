# PushAskSheet — «Сповістити, коли {Who} відповість?»

Trace ID: D24-P1, DEC-264, DEC-267 · board `PushAsk` · #7460

## Purpose

Asks for the push permission of THIS device at the one moment it is worth asking: right after an action whose answer the person waits for. Never at first sign-in.

## Where it comes from

- `PushAskPrompt` (scoped service) is told by an action: `OfferAsync(who, context)`. Today the one caller is `SubstitutionHostSheet`: the host asked a teacher to take a class («Запросити») — `outcome == Asked`; an instructor without an account is assigned at once and nothing is awaited.
- `PushAskHost` (mounted once in `MainLayout`) draws the one offered sheet.

## When it is NOT shown

- the browser already answered (`granted`, `denied`) or push is `unsupported` — `flowosPushState`;
- the person said «Не зараз» less than 30 days ago on this device — `PushAskPrompt.ShouldAsk` (a refusal is per device, as push is: `localStorage` key `flowos.push.ask.declinedAt` holds the epoch-ms).

## Content (board PushAsk)

`FlowSheet` + `PanelStepChrome`: title «Сповістити, коли {Who} відповість?», the context line («Запит на заміну · ср, 14 жовт., 19:00»), one row «Цей пристрій — push, навіть коли FlowOS закрито»; on an iPhone tab that is not on the home screen yet (`ios-tab`) the hint «На iPhone спершу додайте FlowOS на головний екран» with «Як?» (opens `PushHowToSheet`) and the main key is disabled. One main key «Сповіщати» (phone: round key in the sheet, 1024 px: the panel's foot) — the tap is the gesture that asks the browser, then the sheet closes.

## Closing = «Не зараз»

The scrim, Esc and a swipe close the sheet and store the refusal with its date. The sheet has no other key.
