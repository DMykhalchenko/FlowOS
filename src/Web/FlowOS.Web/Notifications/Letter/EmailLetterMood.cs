// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Notifications.Letter;

/// <summary>
/// The six moods of the transactional letter shell (docs/ui/components/EmailLetter/spec.md §The six moods,
/// component-canon.md §14).
/// </summary>
/// <remarks>
/// <para>A mood is a PAIR — (accent ink, block set) — not a colour. Two moods may share an ink and differ
/// structurally, and two do: <see cref="Key"/> and <see cref="Settled"/> are both `--take-ink`,
/// <see cref="Window"/> and <see cref="Queue"/> are both `--ouchre-ink`. There are more distinguishable
/// letter purposes than there are accent tones in the washi palette, and inventing a sixth hue to keep a
/// 1:1 mapping would break §2's discipline for a table's tidiness.</para>
///
/// <para>Named by what the letter ASKS OF THE READER, not by which module sent it — the Ukrainian noun is
/// the eyebrow the reader actually sees.</para>
///
/// <para>Not persisted anywhere: it is derived from the template key on every render, so the append-only
/// rule for ordinal-mapped enums does not apply. Reordering this one is free.</para>
/// </remarks>
internal enum EmailLetterMood
{
    /// КЛЮЧ — you asked for access; here it is. The link IS the message.
    Key,

    /// ЗВЕРШЕНО — something you wanted has settled; nothing to do. No CTA by rule.
    Settled,

    /// РУХ — something moved in work you host. Fact block mandatory.
    Movement,

    /// ВІКНО — yours for a while; act or lose it.
    Window,

    /// ЧЕРГА — a duty with a clock someone else set. No fact block.
    Queue,

    /// ВІДМОВА — we could not do what you asked. No CTA by rule; the action is `reply`.
    Refusal,
}
