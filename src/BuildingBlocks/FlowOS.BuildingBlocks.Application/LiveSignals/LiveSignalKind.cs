// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Application.LiveSignals;

// What happened, in the coarsest terms a screen can act on (D22-Q3). The kind is not persisted, so the set may
// grow without a migration; on a wire (the LISTEN/NOTIFY backplane, #7453) it travels by NAME.
public enum LiveSignalKind
{
    // An open action of a person changed (opened, resolved, expired) — «Потребує дії».
    ActionItemChanged,

    // Something new reached a person's inbox — the «Вхідні» badge and its list.
    InboxChanged,

    // A class changed in a way a screen showing it should re-read (replaced leader, pause, cancellation).
    SlotChanged,

    // A message arrived in a conversation.
    ConversationMessage,

    // D52-X32 — an event of this kind reached the person: the sound of the open app. Appended, not inserted (the kind travels by name, but a new reader should not meet a renumbered old one). «Повідомлення»
    // needs no kind of its own: its sound follows ConversationMessage.
    SoundPayment,

    SoundBooking,

    SoundAttention,
}
