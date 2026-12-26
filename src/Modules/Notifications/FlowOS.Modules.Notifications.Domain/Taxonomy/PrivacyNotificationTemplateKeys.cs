// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// #3883 — the GDPR request notification keys, one per (obligation, outcome). Two audiences that are not
// symmetric: the *_requested pair reaches the platform administrators when a request ARRIVES, and the
// *_completed / *_rejected pairs reach the SUBJECT when it is resolved.
//
// One key per pair rather than one key with a "which obligation" parameter: an export and a deletion ask
// materially different things of an operator, and read as different news to the person — and a parameter
// carrying a localized noun would bake the REQUESTING culture into a row delivered later, since parameters
// are stored at request time and the template is localized at delivery time.
//
// Like NudgeTemplateKeys, these live in Domain so the classification catalog (NotificationTaxonomy, here)
// and the Web handlers/label map share one string each and cannot drift onto different ones. An unregistered
// key does not fail loudly — it falls back to Operational/Normal and a generic in-app title — so a typo in a
// literal would be invisible.
public static class PrivacyNotificationTemplateKeys
{
    public const string ExportRequested = "privacy.export_requested";
    public const string DeletionRequested = "privacy.deletion_requested";
    public const string ExportCompleted = "privacy.export_completed";
    public const string DeletionCompleted = "privacy.deletion_completed";
    public const string ExportRejected = "privacy.export_rejected";
    public const string DeletionRejected = "privacy.deletion_rejected";

    // DEC-326 / DEC-339 item 3 (#7628) — the person withdrew their own deletion request before the spaces were notified; this is the word that it is withdrawn.
    public const string DeletionCancelled = "privacy.deletion_cancelled";

    // #3915 — the same two audiences' arrival keys would be the obvious reuse here, and they are wrong:
    // «A data export request is waiting» is news on the day it arrives and a lie forty days later, when
    // what an administrator needs to hear is that one has been waiting all that time. Distinct keys also
    // keep the reminder's own correlation from ever colliding with the arrival alert's.
    // #4619 — the automated export path's own message, and the one key here that CARRIES something: the
    // link to the assembled archive. Distinct from ExportCompleted, which says the request is closed and
    // is sent by the completion consumer afterwards — this one is what makes it closeable, and it is the
    // message whose transport verdict decides whether the request completes at all.
    public const string ExportReady = "privacy.export_ready";

    public const string ExportPendingReminder = "privacy.export_pending_reminder";
    public const string DeletionPendingReminder = "privacy.deletion_pending_reminder";

    // #4621 — the escalation, three weeks in. Distinct keys again, and for a sharper reason than the
    // reminder pair's: this message says something the reminder never says — that the promised month is
    // about to run out. Reusing the reminder key would make the escalation indistinguishable from the
    // fourth copy of a message the reader has already learned to skim, which is the whole failure mode a
    // deadline alert has to avoid.
    public const string ExportOverdueEscalation = "privacy.export_overdue_escalation";
    public const string DeletionOverdueEscalation = "privacy.deletion_overdue_escalation";

    // DEC-303 item 1 (#10541) — the third obligation, «виправлення»: arrival to the administrators, the outcome to the person, the reminder and the day-21 escalation, one key each as for export and deletion.
    public const string CorrectionRequested = "privacy.correction_requested";
    public const string CorrectionCompleted = "privacy.correction_completed";
    public const string CorrectionRejected = "privacy.correction_rejected";
    public const string CorrectionPendingReminder = "privacy.correction_pending_reminder";
    public const string CorrectionOverdueEscalation = "privacy.correction_overdue_escalation";

    // #13553 — «Нагадати простору»: to the owners and administrators of every space of the account, pressed by the operator.
    public const string DeletionSpaceReminder = "privacy.deletion_space_reminder";

    public static readonly IReadOnlyList<string> All =
    [
        DeletionSpaceReminder,
        ExportRequested,
        DeletionRequested,
        ExportCompleted,
        DeletionCompleted,
        ExportRejected,
        DeletionRejected,
        DeletionCancelled,
        ExportReady,
        ExportPendingReminder,
        DeletionPendingReminder,
        ExportOverdueEscalation,
        DeletionOverdueEscalation,
        CorrectionRequested,
        CorrectionCompleted,
        CorrectionRejected,
        CorrectionPendingReminder,
        CorrectionOverdueEscalation,
    ];
}
