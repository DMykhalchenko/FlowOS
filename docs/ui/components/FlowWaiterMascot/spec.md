# FlowWaiterMascot — the mark waits, asks once and leads to the booking

Trace ID: DEC-452, D52-K24 · boards `Waiter*`, `DeskWaiter*`, `WaiterMotion` · #13678

Status: design only. Nothing is built until the owner approves the boards; the code goes behind a default-off release flag.

## Purpose

One component on the three-drop mark. It shows a short wait, and after a class it asks one question and leads to the booking sheet.

## States

| State | Board | What the person sees |
|---|---|---|
| `Idle` | none | nothing |
| `Loading` | `WaiterLoading` | the drops turn counter-clockwise, the ring stands; a line says what is being opened |
| `Mascot` | `WaiterAsk` | the character and the question «Сподобалось? Повторимо?» |
| `Popped` | `WaiterPressed` | the character gives way under the finger |
| `ActionReady` | `WaiterReady` | the drops are back, the button names the action «Записатися · ср 18:00» |
| calm tone | `WaiterCalm` | the static mark, no face; the action is named at once |

`WaiterFocus` shows the keyboard focus. Every board has a dark version and a 1440 version. Times and curves are on `WaiterMotion`.

## Rules

- **Two presses, and neither books.** The first press opens the action, the second opens the existing booking sheet, where consent, payment and trial are handled as today. A press before the first motion ends is ignored.
- **Calm tone** for psychological support, «Після поранень», rehabilitation and first aid, and for a discipline the system does not know: no face, no merge, no first press. Calm is the default of the component.
- **Loader:** only a short action that has no skeleton, after 300 ms. Lists and pages keep skeletons; a busy key keeps `--busy-spinner`. Work is never prolonged for the motion.
- **Place:** in the flow of «Актуальне», under the class that has just ended. It covers neither content nor the dock. The block keeps its height between states.
- **What is offered:** the next class of the same series that is open, has places and is not yet booked by the person.
- **Not shown:** while a «Довіра» reflection is pending or open, during an air alarm, for a confidential class, when there is nothing to offer.
- **Frequency:** once per class. After `×` no hint for 30 days, on every device of the person.
- **No connection:** the hint is hidden; the page itself says that the connection is lost.

## Accessibility

- One native `<button>` through the question and the action, so the focus stays on it when the text changes. Its name is the question, then the action.
- The mark is decorative (`aria-hidden`). The wait is announced once with `role="status"`.
- Targets are at least 44 px. Focus is `--focus-ring`.
- `prefers-reduced-motion`: no turn, fall, merge or scale; a state is replaced in 120 ms.
- Sound and vibration are those of the round keys (D52-K12) and obey the person's setting.
