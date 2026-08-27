// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Telegram.Domain.Entities;

// The closed, exhaustive set of STUDIO-ADDRESSED content that may ever reach an announcement channel
// (#4504). Nothing naming one person's booking, payment, attendance or trust belongs here — that split
// is enforced by this being the only key type ITelegramAnnouncementSender accepts, not by a runtime check
// a caller has to remember.
public enum TelegramAnnouncementTemplateKey
{
    ClassScheduled = 0,
    ClassChanged = 1,
    ClassCancelled = 2,
    OpenPlaceAvailable = 3,
    // #4599 — a multi-occurrence series scheduled in one operation. Appended, never inserted: this enum is
    // persisted by ordinal (AGENTS.md → Code Conventions).
    SeriesScheduled = 4,
}
